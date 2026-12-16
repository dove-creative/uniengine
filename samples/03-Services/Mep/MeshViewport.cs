using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniEngine.Samples.Mep
{
    internal enum DemoTool { Point, Ring }

    internal class MeshViewport : Control
    {
        // Front
        public DemoScene Scene { get; private set; } = new();
        public DemoTool Tool { get; set; }
        public event Action Changed;

        // Internal --------------------
        // View, which looks along +Z when both angles are zero
        private const float Distance = 7.5f;
        private static readonly Vector3 _target = new(DemoScene.Width / 2f, DemoScene.Height / 2f, 0f);
        private float _yaw = 0.45f;
        private float _pitch = 0.22f;
        private Matrix4x4 _rotation;

        // Input
        private const double ClickRange = 4d;
        private bool _isPressed;
        private bool _isClick;
        private Point _pointer;
        private Vector3 _grabbed;
        // The points of the window that are dragged, or null to turn the view.
        private IReadOnlyList<Vertex> _dragged;
        private MeshPart _hovered;
        private float _hoveredRate;

        // Style
        private static readonly IBrush _background = new SolidColorBrush(Color.Parse("#101B2B"));
        private static readonly IPen _segmentLine = new Pen(new SolidColorBrush(Color.Parse("#101B2B")), 2d);
        private static readonly IPen _line = new Pen(new SolidColorBrush(Color.Parse("#A0101B2B")), 1d);
        private static readonly IPen _innerLine = new Pen(new SolidColorBrush(Color.Parse("#38101B2B")), 1d);
        private static readonly IBrush _mark = new SolidColorBrush(Color.Parse("#F5B866"));
        private static readonly IPen _markLine = new Pen(_mark, 4d);
        private static readonly IPen _pointLine = new Pen(Brushes.White, 1.5d);
        private static readonly Dictionary<int, Color> _colors = new()
        {
            [Wall.Material] = Color.Parse("#8C9BAE"),
            [Wall.GlassMaterial] = Color.Parse("#4F8FB8"),
            [WindowFrame.Material] = Color.Parse("#E4D3B0"),
            [Ring.Material] = Color.Parse("#D98A4B"),
        };


        // Content --------------------
        // Construction
        public MeshViewport()
        {
            ClipToBounds = true;
            UpdateRotation();
        }

        public void Reset()
        {
            Scene.Dispose();
            Scene = new DemoScene();
            Refresh();
        }

        public void ToggleEditing()
        {
            if (Scene.IsEditing) Scene.FinishEditing();
            else Scene.ResumeEditing();
            Refresh();
        }

        // View
        private float FocalLength => (float)Math.Min(Bounds.Width / 5.2d, Bounds.Height / 4d) * Distance;

        private void UpdateRotation() =>
            _rotation = Matrix4x4.CreateRotationY(_yaw) * Matrix4x4.CreateRotationX(-_pitch);

        private Vector3 ToView(Vector3 world) =>
            Vector3.Transform(world - _target, _rotation) + Vector3.UnitZ * Distance;

        private Point ToScreen(Vector3 world)
        {
            var view = ToView(world);
            return new Point(
                Bounds.Width / 2d + view.X / view.Z * FocalLength,
                Bounds.Height / 2d - view.Y / view.Z * FocalLength);
        }

        // The point under the pointer on the front of the wall, where the window lies.
        private Vector3 ToWall(Point point)
        {
            var direction = new Vector3(
                (float)(point.X - Bounds.Width / 2d) / FocalLength,
                (float)(Bounds.Height / 2d - point.Y) / FocalLength,
                1f);
            Matrix4x4.Invert(_rotation, out var back);
            var origin = _target + Vector3.Transform(-Vector3.UnitZ * Distance, back);
            var ray = Vector3.Transform(direction, back);

            return origin - ray * (origin.Z / ray.Z);
        }

        // Drawing --------------------
        // Faces, which come from the written mesh alone, so they look the same when nothing is edited
        public override void Render(DrawingContext context)
        {
            context.FillRectangle(_background, new Rect(Bounds.Size));

            // Each material lies in front of the one before, so sorting within a material is enough.
            foreach (var (material, indices) in Scene.Mesh.Indices)
            {
                DrawFaces(context, indices, _colors[material]);
                if (!Scene.IsEditing) continue;
                if (material == Wall.GlassMaterial) DrawLines(context, Scene.Wall.Element);
                if (material == WindowFrame.Material) DrawLines(context, Scene.Frame.Element);
            }

            if (Scene.IsEditing) DrawMarks(context);
        }

        private void DrawFaces(DrawingContext context, List<int> indices, Color color)
        {
            var light = Vector3.Normalize(new Vector3(-0.5f, 0.75f, -0.8f));
            var (positions, normals) = (Scene.Mesh.Positions, Scene.Mesh.Normals);
            var faces = Enumerable.Range(0, indices.Count / 3)
                .Select(i => (A: indices[i * 3], B: indices[i * 3 + 1], C: indices[i * 3 + 2]))
                .Where(face => IsFacing(positions[face.A], positions[face.B], positions[face.C]))
                .OrderByDescending(face => ToView(positions[face.A] + positions[face.B] + positions[face.C]).Z);

            foreach (var (a, b, c) in faces)
            {
                var normal = Vector3.Normalize(normals[a] + normals[b] + normals[c]);
                var shade = 0.4f + 0.6f * MathF.Max(0f, Vector3.Dot(normal, light));
                var brush = new SolidColorBrush(Color.FromRgb(
                    (byte)(color.R * shade), (byte)(color.G * shade), (byte)(color.B * shade)));
                var outline = new[] { a, b, c }.Select(index => ToScreen(positions[index]));
                context.DrawGeometry(brush, new Pen(brush, 1d), new PolylineGeometry(outline, true));
            }
        }

        private bool IsFacing(Vector3 a, Vector3 b, Vector3 c)
        {
            var (first, second, third) = (ToView(a), ToView(b), ToView(c));
            return Vector3.Dot(Vector3.Cross(second - first, third - first), first) < 0f;
        }

        private bool IsFacing(Edge edge) => edge.Faces.Any(face =>
            Vector3.Dot(Vector3.TransformNormal(face.Normal, _rotation), ToView(face.Center)) < 0f);

        // Structure, where Segments stand out and Edges that only fill an area are faint
        private void DrawLines(DrawingContext context, Element element)
        {
            foreach (var edge in element.Polys.SelectMany(poly => poly.Edges).Where(IsFacing))
                Draw(context, edge.Segment != null ? _segmentLine : edge.IsSmooth ? _innerLine : _line, edge);
        }

        private void DrawMarks(DrawingContext context)
        {
            if (_hovered is Edge edge) Draw(context, _markLine, edge);
            if (Tool != DemoTool.Point) return;

            // A filled point was added and can be removed again.
            foreach (var vertex in Scene.Wall.GetOutline())
            {
                var brush = vertex == _hovered ? _mark : Scene.Wall.IsAddedPoint(vertex) ? Brushes.White : _background;
                context.DrawEllipse(brush, _pointLine, ToScreen(vertex.Position), 5d, 5d);
            }
        }

        private void Draw(DrawingContext context, IPen pen, Edge edge) =>
            context.DrawLine(pen, ToScreen(edge.From.Position), ToScreen(edge.To.Position));

        private void Refresh()
        {
            _hovered = null;
            InvalidateVisual();
            Changed?.Invoke();
        }

        // Input --------------------
        // Pointer
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            (_isPressed, _isClick) = (true, true);
            _pointer = e.GetPosition(this);
            _grabbed = ToWall(_pointer);
            UpdateHovered();

            _dragged = null;

            if (Scene.IsEditing && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                // A side stays one line however many points it has, so it is dragged as a whole.
                if (Tool == DemoTool.Point && _hovered is Vertex vertex) _dragged = new[] { vertex };
                else if (Tool == DemoTool.Point && _hovered is Edge edge) _dragged = edge.Segment.Vertices;
                else if (IsInWindow()) _dragged = Scene.Wall.GetOutline();
            }

            e.Pointer.Capture(this);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var pointer = e.GetPosition(this);
            var moved = pointer - _pointer;

            if (!_isPressed)
            {
                _pointer = pointer;
                UpdateHovered();
                return;
            }

            // What can be clicked can also be dragged, so only the movement tells them apart.
            if (_isClick && Math.Abs(moved.X) + Math.Abs(moved.Y) < ClickRange) return;
            _isClick = false;
            _pointer = pointer;

            if (_dragged == null)
            {
                _yaw = Math.Clamp(_yaw + (float)moved.X * 0.008f, -1.1f, 1.1f);
                _pitch = Math.Clamp(_pitch + (float)moved.Y * 0.008f, -0.8f, 0.9f);
                UpdateRotation();
                _hovered = null;
                InvalidateVisual();
                return;
            }

            // At a limit the part stays behind, and it is picked up again where it was grabbed.
            _grabbed += Scene.Move(_dragged, ToWall(pointer) - _grabbed);
            Refresh();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _isPressed = false;
            e.Pointer.Capture(null);
            if (!_isClick || !Scene.IsEditing || e.InitialPressMouseButton != MouseButton.Left) return;

            if (_hovered is Edge edge && Tool == DemoTool.Ring) Scene.AddRing(edge, _hoveredRate);
            else if (_hovered is Edge side) Scene.TryAddPoint(side, _hoveredRate);
            else if (_hovered is Vertex vertex && Scene.Wall.IsAddedPoint(vertex)) Scene.TryRemovePoint(vertex);
            else return;

            Refresh();
            UpdateHovered();
        }

        // Search
        private void UpdateHovered()
        {
            var before = _hovered;
            _hovered = Scene.IsEditing && Tool == DemoTool.Point ? FindPoint() : null;
            if (_hovered == null && Scene.IsEditing) _hovered = FindEdge();
            if (_hovered != before) InvalidateVisual();
        }

        private Vertex FindPoint() => Scene.Wall.GetOutline()
            .FirstOrDefault(vertex => Point.Distance(ToScreen(vertex.Position), _pointer) < 10d);

        private Edge FindEdge()
        {
            var edges = Tool == DemoTool.Point
                ? Scene.Wall.Sides.SelectMany(side => side.Edges)
                : Scene.Frame.Element.Polys[0].Segments.SelectMany(rail => rail.Edges).Where(IsFacing);
            var (found, nearest) = ((Edge)null, 8d);

            foreach (var edge in edges)
            {
                var (from, to) = (ToScreen(edge.From.Position), ToScreen(edge.To.Position));
                var line = to - from;
                var length = line.X * line.X + line.Y * line.Y;
                if (length < 1d) continue;

                var rate = Math.Clamp(Avalonia.Vector.Dot(_pointer - from, line) / length, 0d, 1d);
                var distance = Point.Distance(_pointer, from + line * rate);
                if (distance >= nearest) continue;

                // The middle of a line on the screen is nearer to its far end in the world.
                var (near, far) = (rate * ToView(edge.From.Position).Z, (1d - rate) * ToView(edge.To.Position).Z);
                (found, nearest, _hoveredRate) = (edge, distance, (float)(near / (near + far)));
            }

            return found;
        }

        private bool IsInWindow()
        {
            var positions = Scene.Wall.GetOutline().Select(vertex => vertex.Position).ToArray();
            var isInside = false;

            for (int i = 0; i < positions.Length; i++)
            {
                var (a, b) = (positions[i], positions[(i + 1) % positions.Length]);
                if (a.Y > _grabbed.Y == b.Y > _grabbed.Y) continue;
                if (_grabbed.X < a.X + (b.X - a.X) * (_grabbed.Y - a.Y) / (b.Y - a.Y)) isInside = !isInside;
            }

            return isInside;
        }
    }
}
