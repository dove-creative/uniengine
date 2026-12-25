using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BlackThunder.LineCraft;
using Point = Avalonia.Point;
using Vector = Avalonia.Vector;

namespace BlackThunder.UniEngine.Samples.LineCraft
{
    internal class SceneViewport : Control
    {
        // Front
        public DemoScene Scene { get; private set; } = new();
        public event Action Changed;

        // Control
        public bool ShowsNames { get; set; } = true;

        // Internal --------------------
        // An axis as it is drawn: beside the bars, so that both can be seen, and dragged along one plane.
        private record Guide(string Name, Line Line, Vector3 Offset, Vector3 PlaneNormal, Color Color);

        // A Node, or a point that is attached to a line. After an edit it can be another object with the same name.
        private record Handle(Guide Guide, string Name, Vector3 Position, bool IsNode)
        {
            public bool IsSame(Handle other) => Guide.Name == other?.Guide.Name && Name == other.Name;
        }

        // View, which looks along +Z when both angles are zero
        private static readonly Vector3 _target = new(3f, 2.4f, 0.8f);
        private float _distance = 15f;
        private float _yaw = -0.5f;
        private float _pitch = 0.36f;
        private Matrix4x4 _rotation;

        // Input
        private bool _isPressed;
        private Point _pointer;
        private Handle _hovered;
        private Vector3 _grabbed;

        // Style
        private const int Sharpness = 2;
        // For each material number: bars, and the panes above and below.
        private static readonly Color[] _colors =
        {
            Color.Parse("#A9B2BC"), Color.Parse("#6FA8C9"), Color.Parse("#3F6E8C"),
        };
        private static readonly Color _seamColor = Color.Parse("#1B1D20");
        private static readonly Color _acrossColor = Color.Parse("#5CA3E6");
        private static readonly Color _upColor = Color.Parse("#3FBF5F");
        private static readonly IBrush _hoverBrush = new SolidColorBrush(Color.Parse("#FFC86B"));
        private static readonly IBrush _pointBrush = new SolidColorBrush(_seamColor);
        private static readonly IBrush _otherBrush = new SolidColorBrush(Color.Parse("#8A9099"));
        private static readonly Typeface _typeface = new("Consolas, Malgun Gothic");
        private static readonly IBrush _background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0d, 0d, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0d, 1d, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#26282B"), 0d), new GradientStop(Color.Parse("#45484C"), 1d),
            },
        };
        private DepthImage _image;
        private PixelSize _imageSize;


        // Content --------------------
        // Construction
        public SceneViewport()
        {
            ClipToBounds = true;
            RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
            UpdateRotation();
        }

        public void Reset()
        {
            Scene.Dispose();
            Scene = new DemoScene();
            Refresh();
        }

        public void Edit(Action<DemoScene> edit)
        {
            edit(Scene);
            Refresh();
        }

        private void Refresh()
        {
            _hovered = null;
            InvalidateVisual();
            Changed?.Invoke();
        }

        // Lines --------------------
        private IEnumerable<Guide> GetGuides()
        {
            yield return new Guide(
                DemoScene.BeamName, Scene.Beam, Vector3.UnitY * 0.5f, Vector3.UnitY, _acrossColor);
            yield return new Guide(
                DemoScene.AcrossName, Scene.Across, Vector3.UnitY * -0.4f, Vector3.UnitZ, _acrossColor);
            yield return new Guide(
                DemoScene.UpName, Scene.Up, Vector3.UnitX * -0.4f, Vector3.UnitZ, _upColor);
        }

        private IEnumerable<Handle> GetHandles()
        {
            foreach (var guide in GetGuides())
            {
                foreach (var point in DemoScene.GetPoints(guide.Line))
                    yield return new Handle(guide, Scene.GetName(point.Pin), point.Position + guide.Offset, false);
                foreach (var node in Scene.GetNodes(guide.Name))
                    yield return new Handle(guide, Scene.GetName(node), node.Position + guide.Offset, true);
            }
        }

        private void Drag(Handle handle, Vector3 position)
        {
            var place = position - handle.Guide.Offset;
            if (handle.IsNode) Scene.Move(handle.Name, place);
            else Scene.Slide(handle.Name, handle.Guide.Name, GetDistance(handle.Guide.Line, place));
        }

        // Puts a point to where the pointer is on a line.
        private void AddPoint()
        {
            var guide = GetGuides().FirstOrDefault(each => IsUnderPointer(each));
            if (guide == null) return;

            var origin = guide.Line.Points[0].Position + guide.Offset;
            if (ToPlane(_pointer, origin, guide.PlaneNormal) is { } position)
                Edit(scene => scene.AddPoint(guide.Name, GetDistance(guide.Line, position - guide.Offset)));
        }

        private bool IsUnderPointer(Guide guide)
        {
            var places = guide.Line.Points.Select(point => ToScreen(point.Position + guide.Offset)).ToArray();
            return places.Skip(1).Zip(places, GetGap).Any(gap => gap < 8d);

            double GetGap(Point to, Point from)
            {
                var (leg, way) = (to - from, _pointer - from);
                var length = leg.X * leg.X + leg.Y * leg.Y;
                var rate = length > 0d ? Math.Clamp((way.X * leg.X + way.Y * leg.Y) / length, 0d, 1d) : 0d;
                return Point.Distance(_pointer, from + leg * rate);
            }
        }

        // The way along a line to the place that is nearest to a position.
        private static float GetDistance(Line line, Vector3 position)
        {
            var (distance, nearest) = (0f, float.PositiveInfinity);

            for (int i = 1; i < line.Points.Count; i++)
            {
                var (from, to) = (line.Points[i - 1], line.Points[i]);
                var leg = to.Position - from.Position;
                var rate = Math.Clamp(Vector3.Dot(position - from.Position, leg) / leg.LengthSquared(), 0f, 1f);
                var gap = Vector3.Distance(position, from.Position + leg * rate);
                if (gap < nearest) (nearest, distance) = (gap, from.Distance + leg.Length() * rate);
            }

            return distance;
        }

        // View --------------------
        private float FocalLength => (float)Math.Min(Bounds.Width / 11d, Bounds.Height / 7.6d) * 15f;

        private void UpdateRotation() =>
            _rotation = Matrix4x4.CreateRotationY(_yaw) * Matrix4x4.CreateRotationX(-_pitch);

        private Vector3 ToView(Vector3 world) =>
            Vector3.Transform(world - _target, _rotation) + Vector3.UnitZ * _distance;

        // The inverse of the distance changes evenly along a line on the screen.
        private Vector3 ToImage(Vector3 view) => new(
            (float)Bounds.Width / 2f + view.X / view.Z * FocalLength,
            (float)Bounds.Height / 2f - view.Y / view.Z * FocalLength,
            1f / view.Z);

        private Point ToScreen(Vector3 world)
        {
            var point = ToImage(ToView(world));
            return new Point(point.X, point.Y);
        }

        // The place under the pointer on a plane through the origin. Null when the plane is seen from its side.
        private Vector3? ToPlane(Point point, Vector3 origin, Vector3 normal)
        {
            Matrix4x4.Invert(_rotation, out var back);
            var eye = _target + Vector3.Transform(-Vector3.UnitZ * _distance, back);
            var ray = Vector3.Normalize(Vector3.Transform(new Vector3(
                (float)(point.X - Bounds.Width / 2d) / FocalLength,
                (float)(Bounds.Height / 2d - point.Y) / FocalLength,
                1f), back));
            var slope = Vector3.Dot(ray, normal);
            var way = Vector3.Dot(origin - eye, normal) / slope;

            return MathF.Abs(slope) > 0.05f && way > 0f && way < 100f ? eye + ray * way : null;
        }

        // Drawing --------------------
        public override void Render(DrawingContext context)
        {
            var area = new Rect(Bounds.Size);
            context.FillRectangle(_background, area);

            if (TryDrawBars(out var image))
                using (image) context.DrawImage(image, area);
            foreach (var guide in GetGuides()) DrawGuide(context, guide);
            DrawOtherLines(context);
            foreach (var handle in GetHandles().OrderBy(handle => handle.IsNode)) DrawHandle(context, handle);
        }

        private bool TryDrawBars(out WriteableBitmap bitmap)
        {
            bitmap = null;
            var scale = (float)((TopLevel.GetTopLevel(this)?.RenderScaling ?? 1d) * Sharpness);
            var size = new PixelSize((int)(Bounds.Width * scale), (int)(Bounds.Height * scale));
            if (size.Width < 1 || size.Height < 1) return false;

            if (_image == null || _imageSize != size)
                (_image, _imageSize) = (new DepthImage(size.Width, size.Height), size);
            _image.Clear();
            DrawFaces(_image, scale);
            DrawSeams(_image, scale);
            bitmap = _image.ToBitmap();

            return true;
        }

        // These come from the written mesh alone.
        private void DrawFaces(DepthImage image, float scale)
        {
            var light = Vector3.Normalize(new Vector3(-0.4f, 0.8f, -0.6f));
            var positions = Scene.Mesh.Positions;
            var views = positions.Select(ToView).ToArray();

            foreach (var (material, indices) in Scene.Mesh.Indices)
                for (int i = 0; i < indices.Count; i += 3)
                {
                    var (a, b, c) = (indices[i], indices[i + 1], indices[i + 2]);
                    if (!IsFacing(views[a], views[b], views[c])) continue;

                    var normal = Vector3.Normalize(
                        Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]));
                    var shade = 0.35f + 0.65f * MathF.Max(0f, Vector3.Dot(normal, light));
                    image.DrawTriangle(
                        ToPixel(views[a], scale), ToPixel(views[b], scale), ToPixel(views[c], scale),
                        GetColor(_colors[material], shade));
                }
        }

        private void DrawSeams(DepthImage image, float scale)
        {
            var seams = Scene.Model.Elements.SelectMany(bar => bar.Polys).SelectMany(poly => poly.Segments);

            foreach (var edge in seams.SelectMany(seam => seam.Edges))
            {
                var (from, to) = (ToView(edge.From.Position), ToView(edge.To.Position));
                if (from.Z > 0.1f && to.Z > 0.1f)
                    image.DrawLine(ToPixel(from, scale), ToPixel(to, scale), Sharpness, GetColor(_seamColor, 1f));
            }
        }

        private Vector3 ToPixel(Vector3 view, float scale) => ToImage(view) * new Vector3(scale, scale, 1f);

        private static bool IsFacing(Vector3 a, Vector3 b, Vector3 c) =>
            MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) > 0.1f && Vector3.Dot(Vector3.Cross(b - a, c - a), a) < 0f;

        private static int GetColor(Color color, float shade) =>
            255 << 24 | (int)(color.R * shade) << 16 | (int)(color.G * shade) << 8 | (int)(color.B * shade);

        private void DrawGuide(DrawingContext context, Guide guide)
        {
            var pen = new Pen(new SolidColorBrush(guide.Color), 4d, lineCap: PenLineCap.Round);
            var points = guide.Line.Points.Select(point => ToScreen(point.Position + guide.Offset)).ToArray();
            for (int i = 1; i < points.Length; i++) context.DrawLine(pen, points[i - 1], points[i]);
            if (points.Length > 0) Write(context, guide.Name, points[^1] + new Vector(14d, 4d), pen.Brush);
        }

        // Lines that somebody has written, but which are no axis.
        private void DrawOtherLines(DrawingContext context)
        {
            foreach (var line in Scene.GetOtherLines().Where(line => line.Length > 0f))
            {
                var (from, to) = (ToScreen(line.From.Position), ToScreen(line.To.Position));
                context.DrawLine(new Pen(_otherBrush, 2d), from, to);
                Write(context, Scene.GetName(line), from + (to - from) / 2d + new Vector(6d, 4d), _otherBrush);
                foreach (var (node, place) in new[] { (line.From, from), (line.To, to) })
                {
                    context.DrawEllipse(_pointBrush, new Pen(_otherBrush, 2d), place, 4d, 4d);
                    Write(context, Scene.GetName(node), place + new Vector(6d, -18d), _otherBrush);
                }
            }
        }

        private void DrawHandle(DrawingContext context, Handle handle)
        {
            var brush = handle.IsSame(_hovered) ? _hoverBrush : handle.IsNode ? Brushes.White : _pointBrush;
            var (place, size) = (ToScreen(handle.Position), handle.IsNode ? 6d : 4.5d);

            context.DrawEllipse(brush, new Pen(new SolidColorBrush(handle.Guide.Color), 2d), place, size, size);
            Write(context, handle.Name, place + new Vector(6d, -20d), Brushes.White);
        }

        private void Write(DrawingContext context, string text, Point place, IBrush brush)
        {
            if (!ShowsNames || text == null) return;
            context.DrawText(new FormattedText(
                text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 12d, brush), place);
        }

        // Input --------------------
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            _pointer = e.GetPosition(this);
            _hovered = FindHandle();

            var isLeft = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
            if (isLeft && e.ClickCount == 2 && _hovered == null) AddPoint();
            else if (!isLeft && _hovered is { IsNode: false } handle) Edit(scene => scene.Remove(handle.Name));
            else Grab(isLeft);
            e.Pointer.Capture(this);
        }

        private void Grab(bool isLeft)
        {
            _isPressed = true;
            if (!isLeft) _hovered = null;

            // The handle keeps its distance to the pointer.
            if (_hovered != null)
                _grabbed = _hovered.Position
                    - (ToPlane(_pointer, _hovered.Position, _hovered.Guide.PlaneNormal) ?? _hovered.Position);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var moved = e.GetPosition(this) - _pointer;
            _pointer = e.GetPosition(this);

            if (!_isPressed) _hovered = FindHandle();
            else if (_hovered == null)
            {
                _yaw = Math.Clamp(_yaw + (float)moved.X * 0.008f, -1.4f, 1.4f);
                _pitch = Math.Clamp(_pitch + (float)moved.Y * 0.008f, -0.6f, 1.4f);
                UpdateRotation();
            }
            else if (ToPlane(_pointer, _hovered.Position, _hovered.Guide.PlaneNormal) is { } position)
            {
                var handle = _hovered;
                Drag(handle, position + _grabbed);
                Refresh();
                _hovered = GetHandles().FirstOrDefault(handle.IsSame);
            }

            InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _isPressed = false;
            Scene.EndDrag();
            e.Pointer.Capture(null);
            _hovered = FindHandle();
            InvalidateVisual();
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            _distance = Math.Clamp(_distance * MathF.Pow(0.9f, (float)e.Delta.Y), 6f, 40f);
            InvalidateVisual();
        }

        private Handle FindHandle() => GetHandles()
            .Select(handle => (Handle: handle, Distance: Point.Distance(ToScreen(handle.Position), _pointer)))
            .Where(each => each.Distance < 11d)
            .OrderBy(each => !each.Handle.IsNode).ThenBy(each => each.Distance)
            .Select(each => each.Handle).FirstOrDefault();
    }
}
