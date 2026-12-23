using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Draws the written mesh of a scene, and turns its Avenues by the ends of their lines.
    internal class SceneViewport : Control
    {
        // Front
        public DemoScene Scene { get; private set; } = new RoadScene(RoadKind.OuterEnds, SpineShape.Straight);
        public bool ShowsTriangles
        {
            get => _showsTriangles;
            set
            {
                _showsTriangles = value;
                InvalidateVisual();
            }
        }
        // With the Spines beside them.
        public bool ShowsLanes
        {
            get => _showsLanes;
            set
            {
                _showsLanes = value;
                InvalidateVisual();
            }
        }
        // Those that were built the last time stand out.
        public bool ShowsRegions
        {
            get => _showsRegions;
            set
            {
                _showsRegions = value;
                InvalidateVisual();
            }
        }
        public event Action Changed;

        // Internal --------------------
        private bool _showsTriangles;
        private bool _showsLanes = true;
        private bool _showsRegions;

        // View, from straight above when the pitch is a right angle
        private const float StartDistance = 90f;
        private Vector3 _target;
        private float _distance;
        private float _yaw;
        private float _pitch;
        private Matrix4x4 _rotation;

        // Input
        private PointerUpdateKind _pressed = PointerUpdateKind.Other;
        private Point _pointer;
        private Node _hovered;

        // Style
        private const int Sharpness = 2;
        private static readonly Dictionary<int, RoadTexture> _textures = Enum.GetValues<RoadMaterial>()
            .ToDictionary(material => (int)material, RoadTexture.Create);
        private static readonly Vector4 _edgeColor = new(0.45f, 0.65f, 0.85f, 1f);
        private static readonly IBrush _background = new SolidColorBrush(Color.Parse("#111315"));
        private static readonly IBrush _hoverBrush = new SolidColorBrush(Color.Parse("#FFC86B"));
        private static readonly IPen _spinePen = new Pen(new SolidColorBrush(Color.Parse("#FF4B4B")), 2d);
        private static readonly IPen _regionPen = new Pen(new SolidColorBrush(Color.Parse("#4E6E8E")), 1d);
        private static readonly IPen _changedPen = new Pen(new SolidColorBrush(Color.Parse("#FFC86B")), 1.8d);
        // By the names of the roads that the vehicles come from.
        private static readonly Dictionary<char, IPen> _lanePens = new[]
        {
            ("W", "#6F80F2"), ("NA", "#F4F06A"), ("EB", "#E560DA"), ("C", "#F59A52"), ("SD", "#6BEE8A"),
        }.SelectMany(pair => pair.Item1.Select(name => (name, pair.Item2))).ToDictionary(
            pair => pair.name, pair => (IPen)new Pen(new SolidColorBrush(Color.Parse(pair.Item2)), 1.8d));
        private DepthImage _image;
        private PixelSize _imageSize;


        // Content --------------------
        // Construction
        public SceneViewport()
        {
            ClipToBounds = true;
            RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
            ResetView();
        }

        // It ends the scene before it.
        public void Show(DemoScene scene)
        {
            Scene.Dispose();
            Scene = scene;
            Refresh();
        }

        public void ResetView()
        {
            (_target, _distance, _yaw, _pitch) = (Vector3.Zero, StartDistance, 0f, MathF.PI / 2f);
            UpdateRotation();
            InvalidateVisual();
        }

        // The next pointer event finds what is under it again.
        private void Refresh()
        {
            _hovered = null;
            InvalidateVisual();
            Changed?.Invoke();
        }

        // View --------------------
        private float FocalLength =>
            (float)Math.Min(Bounds.Width / Scene.Size.X, Bounds.Height / Scene.Size.Y) * StartDistance;

        private void UpdateRotation() =>
            _rotation = Matrix4x4.CreateRotationY(_yaw) * Matrix4x4.CreateRotationX(-_pitch);

        private Vector3 ToView(Vector3 world) =>
            Vector3.Transform(world - _target, _rotation) + Vector3.UnitZ * _distance;

        // The inverse of the distance changes evenly along a line on the screen.
        private Vector3 ToImage(Vector3 view) => new(
            (float)Bounds.Width / 2f + view.X / view.Z * FocalLength,
            (float)Bounds.Height / 2f - view.Y / view.Z * FocalLength,
            1f / view.Z);

        // A place of a planar line lies on the ground.
        private Point ToScreen(Vector2 place)
        {
            var point = ToImage(ToView(new Vector3(place.X, 0f, place.Y)));
            return new Point(point.X, point.Y);
        }

        // The place on the ground under the pointer. Null when the ground is seen from its side there.
        private Vector2? ToGround(Point point)
        {
            Matrix4x4.Invert(_rotation, out var back);
            var eye = _target + Vector3.Transform(-Vector3.UnitZ * _distance, back);
            var ray = Vector3.Normalize(Vector3.Transform(new Vector3(
                (float)(point.X - Bounds.Width / 2d) / FocalLength,
                (float)(Bounds.Height / 2d - point.Y) / FocalLength,
                1f), back));
            if (ray.Y > -0.05f) return null;

            var place = eye - ray * (eye.Y / ray.Y);
            return new Vector2(place.X, place.Z);
        }

        // Drawing --------------------
        public override void Render(DrawingContext context)
        {
            var area = new Rect(Bounds.Size);
            context.FillRectangle(_background, area);

            if (TryDrawMesh(out var image))
                using (image) context.DrawImage(image, area);
            if (ShowsRegions) DrawRegions(context);
            if (ShowsLanes)
                foreach (var (group, lane) in Scene.Lanes) DrawLane(context, lane.Path, _lanePens[group]);
            DrawSpines(context);
        }

        private bool TryDrawMesh(out WriteableBitmap bitmap)
        {
            bitmap = null;
            var scale = (float)((TopLevel.GetTopLevel(this)?.RenderScaling ?? 1d) * Sharpness);
            var size = new PixelSize((int)(Bounds.Width * scale), (int)(Bounds.Height * scale));
            if (size.Width < 1 || size.Height < 1) return false;

            if (_image == null || _imageSize != size)
                (_image, _imageSize) = (new DepthImage(size.Width, size.Height), size);
            _image.Clear();
            DrawFaces(_image, scale);
            bitmap = _image.ToBitmap();

            return true;
        }

        // It comes from the written mesh alone. The materials are in the order of their heights, so that the pavement
        // is there when a texture with holes comes.
        private void DrawFaces(DepthImage image, float scale)
        {
            var mesh = Scene.Mesh;
            var views = mesh.Positions.Select(ToView).ToArray();
            var pixels = views.Select(view => ToImage(view) * new Vector3(scale, scale, 1f)).ToArray();

            foreach (var (material, indices) in mesh.Indices)
                foreach (var (a, b, c) in GetFaces(indices, views))
                    image.DrawTriangle(
                        (pixels[a], mesh.UVs[a]), (pixels[b], mesh.UVs[b]), (pixels[c], mesh.UVs[c]),
                        _textures[material]);

            if (!ShowsTriangles) return;
            foreach (var (a, b, c) in mesh.Indices.Values.SelectMany(indices => GetFaces(indices, views)))
            {
                image.DrawLine(pixels[a], pixels[b], 1, _edgeColor);
                image.DrawLine(pixels[b], pixels[c], 1, _edgeColor);
                image.DrawLine(pixels[c], pixels[a], 1, _edgeColor);
            }
        }

        private static IEnumerable<(int A, int B, int C)> GetFaces(List<int> indices, Vector3[] views)
        {
            for (int i = 0; i < indices.Count; i += 3)
                if (IsFacing(views[indices[i]], views[indices[i + 1]], views[indices[i + 2]]))
                    yield return (indices[i], indices[i + 1], indices[i + 2]);
        }

        private static bool IsFacing(Vector3 a, Vector3 b, Vector3 c) =>
            MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) > 0.1f && Vector3.Dot(Vector3.Cross(b - a, c - a), a) < 0f;

        // With an arrow at its end.
        private void DrawLane(DrawingContext context, Segment path, IPen pen)
        {
            var places = DrawLine(context, path.Hinges, pen);
            if (places.Length < 2) return;

            var (before, tip) = (places[^2], places[^1]);
            var way = (tip - before) / Math.Max(Point.Distance(before, tip), 1e-6d);
            var side = new Avalonia.Vector(-way.Y, way.X);
            var head = new StreamGeometry();
            using (var drawing = head.Open())
            {
                drawing.BeginFigure(tip, true);
                drawing.LineTo(tip - way * 9d + side * 4d);
                drawing.LineTo(tip - way * 9d - side * 4d);
                drawing.EndFigure(true);
            }

            context.DrawGeometry(pen.Brush, null, head);
        }

        private Point[] DrawLine(DrawingContext context, IEnumerable<Hinge<Vector2, float>> hinges, IPen pen)
        {
            var places = hinges.Select(hinge => ToScreen(hinge.Position)).ToArray();
            for (int i = 1; i < places.Length; i++) context.DrawLine(pen, places[i - 1], places[i]);

            return places;
        }

        // The ones that were just built come last, because neighbors have a side in common.
        private void DrawRegions(DrawingContext context)
        {
            foreach (var region in Scene.Builders.Builders.OrderBy(region => Scene.Changed.Contains(region)))
            {
                var (left, bottom) = (region.Left, region.Bottom);
                var corners = new[]
                {
                    new Vector2(left, bottom), new Vector2(left + region.Width, bottom),
                    new Vector2(left + region.Width, bottom + region.Height), new Vector2(left, bottom + region.Height),
                }.Select(ToScreen).ToArray();
                for (int i = 0; i < corners.Length; i++)
                    context.DrawLine(
                        Scene.Changed.Contains(region) ? _changedPen : _regionPen, corners[i], corners[(i + 1) % 4]);
            }
        }

        // They would hide the lines that are painted there, and only come with the lanes or while an end is held.
        private void DrawSpines(DrawingContext context)
        {
            if (ShowsLanes || _hovered != null)
                foreach (var avenue in Scene.Avenues) DrawLine(context, avenue.Spine.Line.Hinges, _spinePen);

            foreach (var node in Scene.Nodes)
                context.DrawEllipse(
                    node == _hovered ? _hoverBrush : Brushes.White, _spinePen, ToScreen(node.Position), 6d, 6d);
        }

        // Input --------------------
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            _pointer = e.GetPosition(this);
            _pressed = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
            _hovered = _pressed == PointerUpdateKind.LeftButtonPressed ? FindNode() : null;
            e.Pointer.Capture(this);
            InvalidateVisual();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var (from, to) = (_pointer, e.GetPosition(this));
            _pointer = to;

            if (_pressed == PointerUpdateKind.Other) _hovered = FindNode();
            else if (_hovered != null) Turn(_hovered);
            else if (_pressed == PointerUpdateKind.LeftButtonPressed)
            {
                _yaw += (float)(to.X - from.X) * 0.006f;
                _pitch = Math.Clamp(_pitch + (float)(to.Y - from.Y) * 0.006f, 0.2f, MathF.PI / 2f);
                UpdateRotation();
            }
            else if (ToGround(from) is { } start && ToGround(to) is { } end)
                _target += new Vector3(start.X - end.X, 0f, start.Y - end.Y);

            InvalidateVisual();
        }

        private void Turn(Node end)
        {
            if (ToGround(_pointer) is not { } place) return;

            Scene.Turn(end, place);
            Refresh();
            _hovered = end;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _pressed = PointerUpdateKind.Other;
            _hovered = FindNode();
            e.Pointer.Capture(null);
            InvalidateVisual();
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            _distance = Math.Clamp(_distance * MathF.Pow(0.9f, (float)e.Delta.Y), 12f, 220f);
            InvalidateVisual();
        }

        private Node FindNode() => Scene.Nodes
            .Select(node => (Node: node, Distance: Point.Distance(ToScreen(node.Position), _pointer)))
            .Where(each => each.Distance < 12d)
            .OrderBy(each => each.Distance)
            .Select(each => each.Node).FirstOrDefault();
    }
}
