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
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Draws the written mesh of a scene, and turns its Avenues by the ends of their lines. On a draft it also draws
    // what comes next, and a click does what the tool is for.
    internal class SceneViewport : Control
    {
        // Front
        public DemoScene Scene { get; private set; }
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
        private const float LeastStartDistance = 90f;
        private const float LeastDistance = 12f;
        // In front of the eye.
        private const float NearDepth = 0.1f;
        // A large scene is seen from farther away, so that it does not reach behind the eye.
        private float StartDistance => Math.Max(LeastStartDistance, Scene.Size.X);
        private Vector3 _target;
        private float _distance;
        private float _yaw;
        private float _pitch;
        private Matrix4x4 _rotation;

        // Input
        private PointerUpdateKind _pressed = PointerUpdateKind.Other;
        private Point _pointer;
        private Point _start;
        private Node _hovered;
        // The one that follows the pointer until it is let go.
        private Node _held;
        // A click lets the pointer move a little.
        private const double ClickDistance = 4d;
        // How far from a point the pointer still means it.
        private const double NodeReach = 12d;
        private bool _isDragging;

        // Style
        private const int Sharpness = 2;
        private static readonly Dictionary<int, RoadTexture> _textures = Enum.GetValues<RoadMaterial>()
            .ToDictionary(material => (int)material, RoadTexture.Create);
        private static readonly Vector4 _edgeColor = new(0.45f, 0.65f, 0.85f, 1f);
        private readonly IBrush _background;
        private static readonly IBrush _hoverBrush = new SolidColorBrush(Color.Parse("#FFC86B"));
        private static readonly IPen _spinePen = new Pen(new SolidColorBrush(Color.Parse("#FF4B4B")), 2d);
        private static readonly IPen _regionPen = new Pen(new SolidColorBrush(Color.Parse("#4E6E8E")), 1d);
        private static readonly IPen _changedPen = new Pen(new SolidColorBrush(Color.Parse("#FFC86B")), 1.8d);
        private static readonly IPen _guidePen = new Pen(new SolidColorBrush(Color.Parse("#8C96A0")), 1.4d);
        private static readonly IPen _groundPen = new Pen(new SolidColorBrush(Color.Parse("#24282C")), 1d);
        private const float GroundStep = 10f;
        private static readonly IBrush _lawnBrush = new SolidColorBrush(Color.Parse("#1F3D28"));
        private static readonly IBrush _labelBrush = new SolidColorBrush(Color.Parse("#B0101418"));
        private static readonly Typeface _labelFont = new("Segoe UI, Malgun Gothic");
        private static readonly IPen _draftPen = new Pen(new SolidColorBrush(Color.Parse("#6BEE8A")), 2d);
        private static readonly IPen _freeLanePen = new Pen(new SolidColorBrush(Color.Parse("#6BEE8A")), 1.4d);
        private static readonly IBrush _pickedBrush = new SolidColorBrush(Color.Parse("#806BEE8A"));
        private static readonly IBrush _pointedBrush = new SolidColorBrush(Color.Parse("#406BEE8A"));
        private static readonly IPen _refusedPen = new Pen(
            new SolidColorBrush(Color.Parse("#FF9C7A")), 2d, new DashStyle(new[] { 3d, 3d }, 0d));
        private static readonly IPen _erasedPen = new Pen(new SolidColorBrush(Color.Parse("#FF6B57")), 2d);
        private static readonly IBrush _erasedBrush = new SolidColorBrush(Color.Parse("#70FF4B3A"));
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
        public SceneViewport(DemoScene scene, IBrush background = null)
        {
            Scene = scene;
            _background = background ?? new SolidColorBrush(Color.Parse("#111315"));
            ClipToBounds = true;
            // A click takes the keys away from a text box.
            (Focusable, IsTabStop) = (true, false);
            RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
            ResetView();
        }

        // The scene before it does not end. The view stays between scenes of about the same size.
        public void Show(DemoScene scene)
        {
            EndGesture();
            var distance = StartDistance;
            Scene = scene;
            if (StartDistance != distance) ResetView();
            Refresh();
        }

        public void ResetView()
        {
            (_target, _distance, _yaw, _pitch) = (Vector3.Zero, StartDistance, 0f, MathF.PI / 2f);
            UpdateRotation();
            InvalidateVisual();
        }

        // The next pointer event finds what is under it again.
        public void Refresh()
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
        private Vector3 ToView(Vector2 place) => ToView(new Vector3(place.X, 0f, place.Y));

        private Point ToScreen(Vector2 place) => ToScreen(ToView(place));
        private Point ToScreen(Vector3 view)
        {
            var point = ToImage(view);
            return new Point(point.X, point.Y);
        }

        private bool IsAhead(Vector2 place) => ToView(place).Z > NearDepth;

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
            if (Scene is DraftScene) DrawGround(context);
            DrawLawn(context);

            if (TryDrawMesh(out var image))
                using (image) context.DrawImage(image, area);
            if (ShowsRegions) DrawRegions(context);
            if (ShowsLanes)
                foreach (var (group, lane) in Scene.Lanes) DrawLane(context, lane.Path, _lanePens[group]);
            DrawSpines(context);
            foreach (var (text, place) in Scene.Labels)
                if (IsAhead(place)) DrawLabel(context, text, ToScreen(place));
            if (Scene is DraftScene draft) DrawDraft(context, draft);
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
            MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) > NearDepth && Vector3.Dot(Vector3.Cross(b - a, c - a), a) < 0f;

        // With an arrow at its end.
        private void DrawLane(DrawingContext context, Segment path, IPen pen)
        {
            DrawLine(context, path.Hinges, pen);
            if (path.Hinges.Count < 2 || !path.Hinges.TakeLast(2).All(hinge => IsAhead(hinge.Position))) return;

            var (before, tip) = (ToScreen(path.Hinges[^2].Position), ToScreen(path.Hinges[^1].Position));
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

        private void DrawLine(DrawingContext context, IReadOnlyList<Hinge<Vector2, float>> hinges, IPen pen)
        {
            for (int i = 1; i < hinges.Count; i++) DrawStep(context, pen, hinges[i - 1].Position, hinges[i].Position);
        }

        // Only what lies before the eye.
        private void DrawStep(DrawingContext context, IPen pen, Vector2 from, Vector2 to)
        {
            var (start, end) = (ToView(from), ToView(to));
            if (start.Z <= NearDepth && end.Z <= NearDepth) return;
            if (start.Z <= NearDepth) start = Cut(end, start);
            else if (end.Z <= NearDepth) end = Cut(start, end);
            context.DrawLine(pen, ToScreen(start), ToScreen(end));

            static Vector3 Cut(Vector3 ahead, Vector3 behind) =>
                Vector3.Lerp(ahead, behind, (ahead.Z - NearDepth) / (ahead.Z - behind.Z));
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
                };
                for (int i = 0; i < corners.Length; i++)
                    DrawStep(context,
                        Scene.Changed.Contains(region) ? _changedPen : _regionPen, corners[i], corners[(i + 1) % 4]);
            }
        }

        // They would hide the lines that are painted there, and only come with the lanes or while an end is held.
        private void DrawSpines(DrawingContext context)
        {
            if (ShowsLanes || _hovered != null)
                foreach (var avenue in Scene.Avenues) DrawLine(context, avenue.Spine.Line.Hinges, _spinePen);
            foreach (var guide in Scene.Guides) DrawLine(context, guide.Hinges, _guidePen);
            foreach (var place in Scene.Marks.Where(IsAhead))
                context.DrawEllipse(null, _guidePen, ToScreen(place), 4d, 4d);

            foreach (var node in Scene.Nodes.Where(node => IsAhead(node.Position)))
                context.DrawEllipse(
                    node == _hovered ? _hoverBrush : Brushes.White, _spinePen, ToScreen(node.Position), 6d, 6d);
        }

        // Only as long as all of it lies before the eye.
        private void DrawLawn(DrawingContext context)
        {
            if (Scene.Lawn.Count == 0 || Scene.Lawn.Any(place => !IsAhead(place))) return;

            var lawn = new PolylineGeometry(Scene.Lawn.Select(ToScreen).ToArray(), true);
            context.DrawGeometry(_lawnBrush, null, lawn);
        }

        private static void DrawLabel(DrawingContext context, string text, Point middle)
        {
            var label = new FormattedText(
                text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _labelFont, 13d, Brushes.White);
            var size = new Size(label.Width, label.Height);
            var area = new Rect(middle - new Point(size.Width / 2d, size.Height / 2d), size);
            context.DrawRectangle(_labelBrush, null, area.Inflate(new Thickness(6d, 2d)), 4d, 4d);
            context.DrawText(label, area.TopLeft);
        }

        // Draft --------------------
        // Squares to see how long a road gets.
        private void DrawGround(DrawingContext context)
        {
            var (columns, rows) = ((int)(Scene.Size.X / GroundStep / 2f), (int)(Scene.Size.Y / GroundStep / 2f));

            for (int x = -columns; x <= columns; x++)
                DrawStep(context, _groundPen, new Vector2(x, -rows) * GroundStep, new Vector2(x, rows) * GroundStep);
            for (int y = -rows; y <= rows; y++)
                DrawStep(
                    context, _groundPen, new Vector2(-columns, y) * GroundStep, new Vector2(columns, y) * GroundStep);
        }

        // The Spine of the next road with both edges of its pavement, or only the place where it would start. Or the
        // road that would be erased.
        private void DrawDraft(DrawingContext context, DraftScene draft)
        {
            if (draft.IsPicking) DrawLanes(context, draft);
            if (_isDragging || !IsPointerOver) return;
            if (draft.Erased != null) DrawErased(context, draft.ErasedGround);
            if (draft.Tool is not (DraftTool.Create or DraftTool.Extend) || draft.PointedLane != null) return;
            if (draft.IsPicking && draft.Picked == null) return;
            var pen = draft.CanDraw ? _draftPen : _refusedPen;
            context.DrawEllipse(null, pen, ToScreen(draft.End), 9d, 9d);

            var way = draft.End - draft.Start;
            if (way.Length() < 0.01f) return;
            var right = Vector2.Normalize(new Vector2(way.Y, -way.X));
            foreach (var side in new[] { draft.Sides.Left, 0f, draft.Sides.Right })
                DrawStep(context, pen, draft.Start + right * side, draft.End + right * side);
        }

        // Those that are picked or would be, all along their road, and the places where a road can branch off them.
        private void DrawLanes(DrawingContext context, DraftScene draft)
        {
            foreach (var place in draft.FreeLanes.Select(free => free.Place).Where(IsAhead))
                context.DrawEllipse(null, _freeLanePen, ToScreen(place), 4.5d, 4.5d);
            if (draft.Picked is { } picked)
            {
                foreach (var lane in picked.Lanes) DrawLane(picked.Avenue, lane, picked.Along, _pickedBrush);
                if (IsAhead(picked.Position)) context.DrawEllipse(null, _draftPen, ToScreen(picked.Position), 9d, 9d);
            }
            if (draft.PointedLane is { Avenue: var avenue } pointed && IsPointerOver && !_isDragging)
                DrawLane(avenue, pointed.Lanes[0],
                    draft.Picked?.Avenue == avenue ? draft.Picked.Along : pointed.Along, _pointedBrush);

            void DrawLane(Avenue avenue, Lane lane, float along, IBrush brush)
            {
                var (spine, side) = (avenue.Spine, avenue.Spine.GetPlace(lane.Start).Side);
                var (left, right) = (side - lane.Width / 2f, side + lane.Width / 2f);
                var corners = new[] { (0f, left), (spine.Length, left), (spine.Length, right), (0f, right) }
                    .Select(place => spine.GetPosition(place)).ToArray();
                if (!corners.All(IsAhead)) return;

                context.DrawGeometry(brush, null, new PolylineGeometry(corners.Select(ToScreen).ToArray(), true));
                context.DrawEllipse(_draftPen.Brush, null, ToScreen(spine.GetPosition((along, side))), 4.5d, 4.5d);
            }
        }

        // Its parts lie on each other and are one ground. Only as long as all of it lies before the eye.
        private void DrawErased(DrawingContext context, IReadOnlyList<Area> ground)
        {
            var parts = ground.Select(area => area.Outline.SelectMany(side => side.Hinges.SkipLast(1))
                .Select(hinge => hinge.Position).ToArray()).ToArray();
            if (parts.Length == 0 || !parts.All(corners => corners.All(IsAhead))) return;

            context.DrawGeometry(_erasedBrush, _erasedPen, parts
                .Select(corners => (Geometry)new PolylineGeometry(corners.Select(ToScreen).ToArray(), true))
                .Aggregate((one, other) => new CombinedGeometry(GeometryCombineMode.Union, one, other)));
        }

        private void Aim(DraftScene draft)
        {
            if (ToGround(_pointer) is not { } place) return;
            draft.Point(place, _hovered);
            Changed?.Invoke();
        }

        // Input --------------------
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            Focus();
            (_pointer, _start, _isDragging) = (e.GetPosition(this), e.GetPosition(this), false);
            _pressed = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
            _hovered = _pressed == PointerUpdateKind.LeftButtonPressed ? FindNode() : null;
            _held = Scene.CanTurn ? _hovered : null;
            if (_held != null && ToGround(_pointer) is { } place) Scene.Press(_held, place);
            e.Pointer.Capture(this);
            InvalidateVisual();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var (from, to) = (_pointer, e.GetPosition(this));
            _pointer = to;
            if (_pressed != PointerUpdateKind.Other) _isDragging |= Point.Distance(_start, to) > ClickDistance;

            if (_pressed == PointerUpdateKind.Other)
            {
                _hovered = FindNode();
                if (Scene is DraftScene draft) Aim(draft);
            }
            else if (!_isDragging) return;
            else if (_held != null) Turn(_held);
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
            var isClick = !_isDragging;
            if (_held != null) Scene.EndTurn();
            var pressed = _pressed;
            (_pressed, _held, _isDragging) = (PointerUpdateKind.Other, null, false);
            _hovered = FindNode();
            e.Pointer.Capture(null);

            if (Scene is DraftScene draft)
            {
                Aim(draft);
                if (isClick && pressed == PointerUpdateKind.LeftButtonPressed) Click(draft);
                else if (isClick && pressed == PointerUpdateKind.RightButtonPressed) Stop();
            }
            InvalidateVisual();
        }

        private void Click(DraftScene draft)
        {
            if (!draft.Click()) return;
            Refresh();
            _hovered = FindNode();
            Aim(draft);
        }

        // The next road starts somewhere else, and a point that is dragged goes back. The tool stays.
        public void Stop()
        {
            EndGesture();
            if (Scene is not BrushScene scene) return;
            scene.Stop();
            Refresh();
        }

        // Puts the tool of a draft away as well.
        public void Cancel()
        {
            Stop();
            if (Scene is DraftScene draft) draft.Tool = DraftTool.None;
        }

        // Whatever the pointer does until its button is let go, it has no meaning any more.
        private void EndGesture()
        {
            if (_held != null) Scene.CancelTurn();
            (_pressed, _held, _isDragging) = (PointerUpdateKind.Other, null, false);
        }

        // Another window has come before this one. After a release there is nothing left to end.
        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (_pressed == PointerUpdateKind.Other) return;
            EndGesture();
            Refresh();
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            InvalidateVisual();
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            _distance = Math.Clamp(
                _distance * MathF.Pow(0.9f, (float)e.Delta.Y), LeastDistance, StartDistance * 2.5f);
            InvalidateVisual();
        }

        // No point stands out while a road or a first lane is looked for.
        private Node FindNode()
        {
            if (Scene is DraftScene { Tool: DraftTool.None or DraftTool.Erase }
                or DraftScene { IsPicking: true, Picked: null }) return null;

            return Scene.Nodes.Where(node => IsAhead(node.Position))
                .Select(node => (Node: node, Distance: Point.Distance(ToScreen(node.Position), _pointer)))
                .Where(each => each.Distance < NodeReach)
                .OrderBy(each => each.Distance)
                .Select(each => each.Node).FirstOrDefault();
        }
    }
}
