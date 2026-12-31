using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SelectionSystem;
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

        // View. Lengths are heights of the ground in the middle of the picture, in meters, and angles are in degrees.
        private readonly FlyCameraSystem _camera;
        private const float FieldOfView = 35f;
        // The height that is seen at a distance of 1.
        private static readonly float _spread = 2f * MathF.Tan(FieldOfView * MathF.PI / 360f);
        private const float LeastHeight = 5f;
        // As a part of the whole scene.
        private const float MostShare = 2.5f;
        private const float LeastPitch = 11.5f;
        // In front of the eye. Nothing is cut off far away from it.
        private const float NearDepth = 0.1f;
        private const float FarDepth = 100000f;
        // Before there is a window.
        private static readonly Vector2 _firstScreen = new(900f, 600f);

        // Controls of the view, with the same speeds as in the sample of the Camera System
        // Heights of the picture in a second.
        private const float MoveSpeed = 0.8f;
        // Degrees in a second.
        private const float TurnSpeed = 90f;
        private const float DegreesPerPixel = 0.3f;
        // For one notch of the wheel.
        private const float ZoomStep = 1.2f;
        // A picture that took longer to draw does not make the view jump, in seconds.
        private const float LongestFrame = 0.1f;
        private readonly HashSet<Key> _keys = new();
        // Of the last frame, while keys are held.
        private TimeSpan? _time;
        private bool _isMoving;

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
        // While the pointer has hold of something in a draft.
        private bool _isPulling;
        // Whether the middle button turns the view instead of moving it. That stays until it is let go.
        private bool _isRotating;

        // Style
        private static readonly Dictionary<int, RoadTexture> _textures = Enum.GetValues<RoadMaterial>()
            .ToDictionary(material => (int)material, RoadTexture.Create);
        private static readonly Color _edgeColor = Color.Parse("#73A6D9");
        private static readonly Color _spineColor = Color.Parse("#FF4B4B");
        private static readonly Color _regionColor = Color.Parse("#4E6E8E");
        private static readonly Color _changedColor = Color.Parse("#FFC86B");
        private readonly IBrush _background;
        private static readonly IBrush _hoverBrush = new SolidColorBrush(Color.Parse("#FFC86B"));
        private static readonly IPen _spinePen = new Pen(new SolidColorBrush(_spineColor), 2d);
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
        // Where the other lanes close up.
        private static readonly IPen _closedPen = new Pen(new SolidColorBrush(Color.Parse("#FFA01E")), 2d);
        private static readonly IBrush _closedBrush = new SolidColorBrush(Color.Parse("#70FFA01E"));
        // Selected roads, and the rectangle that selects them.
        private static readonly IPen _selectedPen = new Pen(new SolidColorBrush(Color.Parse("#5CB8FF")), 2d);
        private static readonly IBrush _selectedBrush = new SolidColorBrush(Color.Parse("#505CB8FF"));
        // From a road to the place that it is pulled to.
        private static readonly IPen _bendPen = new Pen(
            new SolidColorBrush(Color.Parse("#B8C2CC")), 1.2d, new DashStyle(new[] { 4d, 3d }, 0d));
        // By the names of the roads that the vehicles come from.
        private static readonly Dictionary<char, Color> _laneColors = new[]
        {
            ("W", "#6F80F2"), ("NA", "#F4F06A"), ("EB", "#E560DA"), ("C", "#F59A52"), ("SD", "#6BEE8A"),
        }.SelectMany(pair => pair.Item1.Select(name => (name, pair.Item2))).ToDictionary(
            pair => pair.name, pair => Color.Parse(pair.Item2));


        // Content --------------------
        // Construction
        public SceneViewport(DemoScene scene, IBrush background = null)
        {
            Scene = scene;
            _background = background ?? new SolidColorBrush(Color.Parse("#111315"));
            ClipToBounds = true;
            // A click takes the keys away from a text box.
            (Focusable, IsTabStop) = (true, false);

            _camera = new FlyCameraSystem(CreateView(Vector3.Zero, 0f, 90f, Scene.Size.Y, _firstScreen));
            _camera.SetPitchLimits(LeastPitch, 90f);
            ResetView();
            SizeChanged += (_, _) =>
            {
                // A minimized window has no size to show a view in.
                if (Bounds.Width >= 1d && Bounds.Height >= 1d)
                    KeepView(Share, new Vector2((float)Bounds.Width, (float)Bounds.Height));
            };
        }

        // The scene before it does not end. The view stays between scenes of about the same size.
        public void Show(DemoScene scene)
        {
            EndGesture();
            var (length, share) = (GetLength(Scene), Share);
            Scene = scene;
            if (GetLength(scene) == length) KeepView(share, Screen);
            else ResetView();
            Refresh();

            // All small scenes are about the same size.
            static float GetLength(DemoScene scene) => MathF.Max(90f, scene.Size.X);
        }

        // All of the scene, from straight above.
        public void ResetView() => SetView(Vector3.Zero, 0f, 90f, 1f, Screen);

        // The next pointer event finds what is under it again.
        public void Refresh()
        {
            _hovered = null;
            InvalidateVisual();
            Changed?.Invoke();
        }

        // What the pointer is at means something else now.
        public void Look()
        {
            if (_pressed == PointerUpdateKind.Other && IsPointerOver) Hover();
            Changed?.Invoke();
            InvalidateVisual();
        }

        // View --------------------
        private Vector2 Screen => _camera.View.Viewport.Size;
        // How much is seen compared to the whole scene.
        private float Share => _camera.VisibleSize.Y / GetWholeHeight(Screen);

        private float GetWholeHeight(Vector2 screen) => MathF.Max(Scene.Size.Y, Scene.Size.X * screen.Y / screen.X);

        // Another size of the picture or of the scene does not change how much of the scene is seen.
        private void KeepView(float share, Vector2 screen)
        {
            var view = _camera.View;
            SetView(view.Center, view.Yaw, view.Pitch, share, screen);
        }

        private void SetView(Vector3 center, float yaw, float pitch, float share, Vector2 screen)
        {
            var whole = GetWholeHeight(screen);
            _camera.SetVisibleHeightLimits(MathF.Min(LeastHeight, whole), whole * MostShare);
            _camera.SetView(CreateView(center, yaw, pitch, whole * share, screen));
            InvalidateVisual();
        }

        private static CameraView3D CreateView(
            Vector3 center, float yaw, float pitch, float height, Vector2 screen) => new(
                center, yaw, pitch, height / _spread, CameraProjection.Perspective(FieldOfView),
                new Viewport(Vector2.Zero, screen), NearDepth, FarDepth);

        // Places --------------------
        // How many pixels 1 m takes up at a distance of 1 m.
        private float FocalLength => Screen.Y / _spread;

        // To the right, up and ahead of the eye.
        private Vector3 ToView(Vector3 world)
        {
            var view = _camera.View;
            var way = world - view.Position;
            return new Vector3(
                Vector3.Dot(way, view.Right), Vector3.Dot(way, view.Up), Vector3.Dot(way, view.Direction));
        }

        // The inverse of the distance changes evenly along a line on the screen.
        private Vector3 ToImage(Vector3 view) => new(
            Screen.X / 2f + view.X / view.Z * FocalLength,
            Screen.Y / 2f - view.Y / view.Z * FocalLength,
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

        // The place on the ground under the pointer, also outside the picture, where a point can still be dragged to.
        // Null when the ground is seen from its side there.
        private Vector2? ToGround(Point point)
        {
            var (view, middle) = (_camera.View, Screen / 2f);
            var ray = Vector3.Normalize(view.Direction
                + view.Right * (((float)point.X - middle.X) / FocalLength)
                + view.Up * ((middle.Y - (float)point.Y) / FocalLength));
            if (ray.Y > -0.05f) return null;

            var place = view.Position - ray * (view.Position.Y / ray.Y);
            return new Vector2(place.X, place.Z);
        }

        // Where the camera holds the ground, measured from the lower left corner. Null where there is none to hold.
        private Vector2? ToHold(Point point) =>
            ToGround(point) == null ? null : new Vector2((float)point.X, Screen.Y - (float)point.Y);

        // Drawing --------------------
        public override void Render(DrawingContext context)
        {
            var area = new Rect(Bounds.Size);
            context.FillRectangle(_background, area);
            if (Scene is DraftScene) DrawGround(context);
            DrawLawn(context);

            context.Custom(CreatePicture());
            DrawNodes(context);
            foreach (var (text, place) in Scene.Labels)
                if (IsAhead(place)) DrawLabel(context, text, ToScreen(place));
            if (Scene is DraftScene draft) DrawDraft(context, draft);
        }

        // What there is most of goes to the graphics card at once, and the rest is drawn over it.
        private RoadPicture CreatePicture()
        {
            var picture = new RoadPicture(Bounds.Size);
            picture.AddMesh(Scene.Mesh, _camera.View, _textures);
            if (ShowsTriangles) picture.AddLines(_edgeColor, 0.5d, GetEdges());
            if (ShowsRegions) AddRegions(picture);
            if (ShowsLanes)
                foreach (var lanes in Scene.Lanes.GroupBy(each => each.Group, each => each.Lane.Path.Hinges))
                {
                    picture.AddLines(_laneColors[lanes.Key], 1.8d, lanes.SelectMany(GetSteps));
                    picture.AddFaces(_laneColors[lanes.Key], lanes.SelectMany(GetArrow));
                }
            // They would hide the lines that are painted there, and only come with the lanes or while an end is held.
            if (ShowsLanes || _hovered != null)
                picture.AddLines(
                    _spineColor, 2d, Scene.Avenues.SelectMany(avenue => GetSteps(avenue.Spine.Line.Hinges)));

            return picture;
        }

        private IEnumerable<(Point From, Point To)> GetEdges()
        {
            var views = Scene.Mesh.Positions.Select(ToView).ToArray();
            foreach (var indices in Scene.Mesh.Indices.Values)
                for (int i = 0; i < indices.Count; i++)
                {
                    var next = i % 3 == 2 ? i - 2 : i + 1;
                    if (GetStep(views[indices[i]], views[indices[next]]) is { } step) yield return step;
                }
        }

        // The ones that were just built come last, because neighbors have a side in common.
        private void AddRegions(RoadPicture picture)
        {
            foreach (var isChanged in new[] { false, true })
                picture.AddLines(
                    isChanged ? _changedColor : _regionColor, isChanged ? 1.8d : 1d,
                    Scene.Builders.Builders.Where(region => Scene.Changed.Contains(region) == isChanged)
                        .SelectMany(GetSides));

            IEnumerable<(Point From, Point To)> GetSides(RoadBuilder region)
            {
                var (left, bottom) = (region.Left, region.Bottom);
                var corners = new[]
                {
                    new Vector2(left, bottom), new Vector2(left + region.Width, bottom),
                    new Vector2(left + region.Width, bottom + region.Height), new Vector2(left, bottom + region.Height),
                };
                for (int i = 0; i < corners.Length; i++)
                    if (GetStep(corners[i], corners[(i + 1) % 4]) is { } side) yield return side;
            }
        }

        // At the end of a lane.
        private IEnumerable<Point> GetArrow(IReadOnlyList<Hinge<Vector2, float>> hinges)
        {
            if (hinges.Count < 2 || !hinges.TakeLast(2).All(hinge => IsAhead(hinge.Position)))
                return Array.Empty<Point>();

            var (before, tip) = (ToScreen(hinges[^2].Position), ToScreen(hinges[^1].Position));
            var way = (tip - before) / Math.Max(Point.Distance(before, tip), 1e-6d);
            var side = new Point(-way.Y, way.X);
            return new[] { tip, tip - way * 9d + side * 4d, tip - way * 9d - side * 4d };
        }

        // Only what lies before the eye.
        private IEnumerable<(Point From, Point To)> GetSteps(IReadOnlyList<Hinge<Vector2, float>> hinges)
        {
            for (int i = 1; i < hinges.Count; i++)
                if (GetStep(hinges[i - 1].Position, hinges[i].Position) is { } step) yield return step;
        }

        private (Point From, Point To)? GetStep(Vector2 from, Vector2 to) => GetStep(ToView(from), ToView(to));
        private (Point From, Point To)? GetStep(Vector3 from, Vector3 to)
        {
            if (from.Z <= NearDepth && to.Z <= NearDepth) return null;
            if (from.Z <= NearDepth) from = Cut(to, from);
            else if (to.Z <= NearDepth) to = Cut(from, to);
            return (ToScreen(from), ToScreen(to));

            static Vector3 Cut(Vector3 ahead, Vector3 behind) =>
                Vector3.Lerp(ahead, behind, (ahead.Z - NearDepth) / (ahead.Z - behind.Z));
        }

        private void DrawLine(DrawingContext context, IReadOnlyList<Hinge<Vector2, float>> hinges, IPen pen)
        {
            foreach (var (from, to) in GetSteps(hinges)) context.DrawLine(pen, from, to);
        }

        private void DrawStep(DrawingContext context, IPen pen, Vector2 from, Vector2 to)
        {
            if (GetStep(from, to) is { } step) context.DrawLine(pen, step.From, step.To);
        }

        private void DrawNodes(DrawingContext context)
        {
            foreach (var guide in Scene.Guides) DrawLine(context, guide.Hinges, _guidePen);
            foreach (var place in Scene.Marks.Where(IsAhead))
                context.DrawEllipse(null, _guidePen, ToScreen(place), 4d, 4d);

            // Where they cannot be taken hold of, they only show where one road ends and the next one begins.
            var size = Scene is DraftScene { IsSelecting: true } ? 2.5d : 6d;
            foreach (var node in Scene.Nodes.Where(node => IsAhead(node.Position)))
                context.DrawEllipse(
                    node == _hovered ? _hoverBrush : Brushes.White, _spinePen, ToScreen(node.Position), size, size);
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
        // road that would be erased. While roads are selected, there is no next one.
        private void DrawDraft(DrawingContext context, DraftScene draft)
        {
            var isDeleting = draft.Handle != TdlHandle.None && (draft.IsDeleting || draft.Marked != null);
            if (draft.IsSelecting)
            {
                DrawSelected(context, draft);
                // Like the points, they only show how the roads lie.
                foreach (var (_, _, place) in draft.Bends) DrawBend(context, _guidePen, place, 6d);
                DrawDragged(context, draft);
                if (_isDragging || !IsPointerOver) return;
                if (isDeleting) DrawMarked(context, draft);
                // The tool is still in the hand where nothing lies.
                if (draft.IsBulldozing && draft.Marked == null) DrawCross(context, _erasedPen);
                return;
            }

            if (draft.IsPicking && !isDeleting) DrawLanes(context, draft);
            if (!isDeleting) DrawBends(context, draft);
            if (draft.IsPulling) DrawChange(context, draft);
            // The road itself shows where it lies, as long as it can lie there.
            if (draft.Bending is { } bending && !draft.CanChange)
            {
                var (left, right) = DraftScene.GetSides(bending.Road);
                foreach (var side in new[] { left, 0f, right })
                    DrawWay(context, _refusedPen, bending.Spine, side);
            }
            DrawDragged(context, draft);
            if (_isDragging || !IsPointerOver) return;
            if (isDeleting) DrawMarked(context, draft);
            else if (draft.Edge != null) DrawChange(context, draft);
            if (isDeleting || draft.PointedLane != null || draft.Edge != null || draft.PointedBend != null) return;
            var pen = draft.CanDraw ? _draftPen : _refusedPen;
            if (draft.AwaitsBend)
            {
                // Not a road yet, but only the direction in which it leaves.
                DrawStep(context, _bendPen, draft.Start, draft.End);
                DrawBend(context, pen, draft.End);
                return;
            }

            context.DrawEllipse(null, pen, ToScreen(draft.End), 9d, 9d);
            if (draft.Bend is { } bend)
            {
                DrawStep(context, _bendPen, draft.Start, bend);
                DrawStep(context, _bendPen, bend, draft.End);
                DrawBend(context, _draftPen, bend);
            }
            foreach (var side in new[] { draft.Sides.Left, 0f, draft.Sides.Right })
                DrawWay(context, pen, draft.Way, side);
        }

        // Beside a way that is straight between two of its places.
        private void DrawWay(DrawingContext context, IPen pen, IReadOnlyList<Vector2> way, float side)
        {
            var places = way.Where((place, i) => i == 0 || Vector2.Distance(place, way[i - 1]) > 0.0001f).ToArray();
            if (places.Length < 2 || Vector2.Distance(places[0], places[^1]) < 0.01f) return;
            var legs = places.Skip(1).Select((place, i) => Vector2.Normalize(place - places[i])).ToArray();
            var beside = places.Select((place, i) =>
            {
                var middle = legs[Math.Max(i - 1, 0)] + legs[Math.Min(i, legs.Length - 1)];
                return middle == default ? place
                    : place + Vector2.Normalize(new Vector2(middle.Y, -middle.X)) * side;
            }).ToArray();
            for (int i = 1; i < beside.Length; i++) DrawStep(context, pen, beside[i - 1], beside[i]);
        }

        // Of a road that is there, all along its Spine.
        private void DrawSide(DrawingContext context, IPen pen, Avenue avenue, float side, Vector2 way = default)
        {
            var places = FindSide(avenue, side);
            for (int i = 1; i < places.Length; i++) DrawStep(context, pen, places[i - 1] + way, places[i] + way);
        }

        private static Vector2[] FindSide(Avenue avenue, float side) => avenue.Spine.Line.Hinges
            .Select(hinge => avenue.Spine.GetPosition((Math.Min(hinge.Distance, avenue.Spine.Length), side))).ToArray();

        // The places that curved roads are pulled to. The pointer is at one of them, or it would be another one.
        private void DrawBends(DrawingContext context, DraftScene draft)
        {
            foreach (var bend in draft.Bends)
            {
                var isBent = draft.Bending?.Road == bend.Road;
                var isPointed = isBent || draft.PointedBend is { } pointed && pointed == bend && !_isDragging;
                if (isPointed)
                {
                    var (from, to) = DraftScene.GetEnds(bend.Road);
                    var place = isBent ? draft.Bending.Value.Bend : bend.Place;
                    foreach (var end in new[] { from, to }) DrawStep(context, _bendPen, end, place);
                }
                if (!isBent) DrawBend(context, isPointed ? _draftPen : _guidePen, bend.Place);
            }

            if (draft.Bending is { } bending)
                DrawBend(context, draft.CanChange ? _draftPen : _refusedPen, bending.Bend);
        }

        private void DrawBend(DrawingContext context, IPen pen, Vector2 place, double size = 7d)
        {
            if (!IsAhead(place)) return;
            var middle = ToScreen(place);
            var corners = new[]
            {
                new Point(0d, -size), new Point(size, 0d), new Point(0d, size), new Point(-size, 0d),
            };
            context.DrawGeometry(
                _labelBrush, pen, new PolylineGeometry(corners.Select(corner => middle + corner).ToArray(), true));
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
                if (CreateGround(avenue, lane) is not { } ground) return;
                var place = avenue.Spine.GetPosition((along, avenue.Spine.GetPlace(lane.Start).Side));
                context.DrawGeometry(brush, null, ground);
                context.DrawEllipse(_draftPen.Brush, null, ToScreen(place), 4.5d, 4.5d);
            }
        }

        // Of a lane, all along its road. Null when a part of it does not lie before the eye.
        private PolylineGeometry CreateGround(Avenue avenue, Lane lane)
        {
            var side = avenue.Spine.GetPlace(lane.Start).Side;
            return CreateGround(avenue, side - lane.Width / 2f, side + lane.Width / 2f);
        }

        private PolylineGeometry CreateGround(Avenue avenue, float left, float right)
        {
            var corners = FindSide(avenue, left).Concat(FindSide(avenue, right).Reverse()).ToArray();

            return corners.All(IsAhead) ? new PolylineGeometry(corners.Select(ToScreen).ToArray(), true) : null;
        }

        // The roads and Junctions that are selected, or would be if the rectangle ended here. Those that it would let go of are
        // orange then, and those that it would take away are red.
        private void DrawSelected(DrawingContext context, DraftScene draft)
        {
            var isAlone = draft.Area != null && !draft.IsDeleting && draft.SelectType == SelectType.Clean;
            var selected = isAlone ? Array.Empty<Avenue>() : draft.Selected;
            var junctions = isAlone ? Array.Empty<Junction>() : draft.SelectedJunctions;
            foreach (var junction in junctions.Except(draft.MarkedJunctions))
                DrawParts(context, draft.GetGround(junction), _selectedPen, _selectedBrush);
            if (draft.Area is not { } area)
            {
                DrawAll(selected.Except(draft.MarkedRoads), _selectedPen, _selectedBrush);
                // What a click would select has only a border, or loses its color with it.
                if (_isDragging || !IsPointerOver || draft.IsDeleting) return;
                var isLeft = draft.SelectType == SelectType.Subtractive;
                if (draft.PointedJunction is { } corner && isLeft == junctions.Contains(corner))
                    DrawParts(context, draft.GetGround(corner), isLeft ? _closedPen : _selectedPen, null);
                if (draft.PointedRoad is not { } road) return;
                if (isLeft == selected.Contains(road))
                    DrawAll(new[] { road }, isLeft ? _closedPen : _selectedPen, null);
                return;
            }

            var isLeaving = !draft.IsDeleting && draft.SelectType == SelectType.Subtractive;
            var (pen, brush) = draft.IsDeleting ? (_erasedPen, _erasedBrush)
                : isLeaving ? (_closedPen, _closedBrush) : (_selectedPen, _selectedBrush);
            DrawAll(selected.Except(area.Roads), _selectedPen, _selectedBrush);
            if (draft.IsDeleting) DrawParts(context, draft.MarkedGround, _erasedPen, _erasedBrush);
            else DrawAll(isLeaving ? area.Roads.Intersect(selected) : area.Roads, pen, brush);

            // What lies in it still has to stand out.
            if (area.Corners.All(IsAhead))
                using (context.PushOpacity(0.35d))
                    context.DrawGeometry(
                        brush, null, new PolylineGeometry(area.Corners.Select(ToScreen).ToArray(), true));
            for (int i = 0; i < area.Corners.Count; i++)
                DrawStep(context, pen, area.Corners[i], area.Corners[(i + 1) % area.Corners.Count]);

            void DrawAll(IEnumerable<Avenue> roads, IPen pen, IBrush brush)
            {
                foreach (var road in roads)
                {
                    var (left, right) = DraftScene.GetSides(road);
                    if (CreateGround(road, left, right) is { } ground) context.DrawGeometry(brush, pen, ground);
                }
            }
        }

        // Where roads would lie that do not follow the pointer, because they cannot move.
        private void DrawDragged(DrawingContext context, DraftScene draft)
        {
            if (draft.IsFollowing || draft.Dragged is not { } dragged) return;
            foreach (var road in dragged.Roads)
            {
                var (left, right) = DraftScene.GetSides(road);
                foreach (var side in new[] { left, 0f, right })
                    DrawSide(context, _refusedPen, road, side, dragged.Way);
            }
        }

        // What a click would take away, and a cross at the pointer. A lane that has to stay only has a broken line.
        // Where the others close up, both edges of the pavement show how wide the road would be.
        private void DrawMarked(DrawingContext context, DraftScene draft)
        {
            if (draft.Marked == null) return;
            // The last lane is the road itself.
            var isClosing = draft.IsClosing && draft.Marked is Lane;
            var pen = !draft.CanDraw ? _refusedPen : isClosing ? _closedPen : _erasedPen;
            if (draft.Marked is not Lane lane) DrawParts(context, draft.MarkedGround, _erasedPen, _erasedBrush);
            else if (CreateGround(lane.Avenue, lane) is { } ground)
                context.DrawGeometry(!draft.CanDraw ? null : isClosing ? _closedBrush : _erasedBrush, pen, ground);

            if (draft.IsClosing && draft.Change is { } change)
            {
                var next = new TemplateSketch(change.Template).Pavement;
                foreach (var side in new[] { next.Left, next.Right }) DrawSide(context, pen, change.Road, side);
            }

            DrawCross(context, pen);
        }

        // At the pointer.
        private void DrawCross(DrawingContext context, IPen pen)
        {
            context.DrawEllipse(_labelBrush, pen, _pointer, 10d, 10d);
            context.DrawLine(pen, _pointer - new Point(4d, 4d), _pointer + new Point(4d, 4d));
            context.DrawLine(pen, _pointer - new Point(-4d, 4d), _pointer + new Point(-4d, 4d));
        }

        // The road as it would be with another lane or with other shoulders, and what the pointer takes hold of there.
        private void DrawChange(DrawingContext context, DraftScene draft)
        {
            var (road, isRight, along) = draft.Edge.Value;
            var (spine, sides) = (road.Spine, DraftScene.GetSides(road));
            // A road gets shorter while its shoulders get wider.
            along = Math.Min(along, spine.Length);
            var pen = draft.Change == null || draft.CanChange ? _draftPen : _refusedPen;
            var edge = isRight ? sides.Right : sides.Left;
            if (draft.Change is not { } change)
            {
                // The edge that can be dragged, or a place for a lane that the road cannot get.
                DrawEdge(edge, draft.Handle == TdlHandle.Shoulder ? _draftPen : _refusedPen);
                if (draft.Handle == TdlHandle.NewLane) DrawPlus(edge, _refusedPen);
                return;
            }

            var next = new TemplateSketch(change.Template).Pavement;
            if (draft.IsPulling)
            {
                DrawEdge(next.Left, pen);
                DrawEdge(next.Right, pen);
                var middle = spine.GetPosition((along, isRight ? next.Right : next.Left));
                if (IsAhead(middle)) DrawLabel(context,
                    FormattableString.Invariant($"갓길 {change.Template.Shoulder:0.##} m"),
                    ToScreen(middle) - new Point(0d, 22d));
                return;
            }

            DrawEdge(edge, pen);
            DrawEdge(isRight ? next.Right : next.Left, pen);
            DrawPlus((edge + (isRight ? next.Right : next.Left)) / 2f, pen);

            void DrawEdge(float side, IPen pen) => DrawSide(context, pen, road, side);

            void DrawPlus(float side, IPen pen)
            {
                var place = spine.GetPosition((along, side));
                if (!IsAhead(place)) return;
                var middle = ToScreen(place);
                context.DrawEllipse(_labelBrush, pen, middle, 10d, 10d);
                context.DrawLine(pen, middle - new Point(5d, 0d), middle + new Point(5d, 0d));
                context.DrawLine(pen, middle - new Point(0d, 5d), middle + new Point(0d, 5d));
            }
        }

        // Its parts lie on each other and are one ground. Only as long as all of it lies before the eye.
        private void DrawParts(DrawingContext context, IReadOnlyList<Vector2[]> parts, IPen pen, IBrush brush)
        {
            if (parts.Count == 0 || !parts.All(corners => corners.All(IsAhead))) return;

            context.DrawGeometry(brush, pen, parts
                .Select(corners => (Geometry)new PolylineGeometry(corners.Select(ToScreen).ToArray(), true))
                .Aggregate((one, other) => new CombinedGeometry(GeometryCombineMode.Union, one, other)));
        }

        private void Aim(DraftScene draft)
        {
            if (ToGround(_pointer) is not { } place) return;
            draft.Point(place, _hovered, ToView(place).Z / FocalLength);
            Changed?.Invoke();
        }

        // Input --------------------
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            Focus();
            // The button that holds something is still down.
            if (_isPulling) return;
            Keep(e.KeyModifiers);
            (_pointer, _start, _isDragging) = (e.GetPosition(this), e.GetPosition(this), false);
            _pressed = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
            _hovered = _pressed == PointerUpdateKind.LeftButtonPressed ? FindNode() : null;
            _held = Scene.CanTurn ? _hovered : null;
            if (_held != null && ToGround(_pointer) is { } place) Scene.Press(_held, place);
            if (_pressed == PointerUpdateKind.LeftButtonPressed && Scene is DraftScene draft)
            {
                Aim(draft);
                _isPulling = ToGround(_pointer) is { } edge && draft.Pull(edge);
                // Before it is dragged, it still looks like something that is clicked.
                if (_isPulling)
                {
                    e.Pointer.Capture(this);
                    return;
                }
            }
            var isMiddle = _pressed == PointerUpdateKind.MiddleButtonPressed;
            _isRotating = isMiddle && e.KeyModifiers.HasFlag(KeyModifiers.Alt);
            if (isMiddle && !_isRotating && ToHold(_pointer) is { } hold) _camera.BeginDrag(hold);
            e.Pointer.Capture(this);
            InvalidateVisual();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var (from, to) = (_pointer, e.GetPosition(this));
            _pointer = to;
            Keep(e.KeyModifiers);
            if (_pressed != PointerUpdateKind.Other) _isDragging |= Point.Distance(_start, to) > ClickDistance;

            if (_pressed == PointerUpdateKind.Other) Hover();
            else if (!_isDragging) return;
            else if (_held != null) Turn(_held);
            else if (_isPulling) PullTo();
            // The near side of the ground follows the pointer.
            else if (_isRotating)
                _camera.Rotate((float)(to.X - from.X) * DegreesPerPixel, (float)(to.Y - from.Y) * DegreesPerPixel);
            else if (_pressed == PointerUpdateKind.MiddleButtonPressed && ToHold(to) is { } hold) _camera.Drag(hold);

            InvalidateVisual();
        }

        private void Hover()
        {
            _hovered = FindNode();
            if (Scene is DraftScene draft) Aim(draft);
        }

        private void PullTo()
        {
            if (Scene is not DraftScene draft || ToGround(_pointer) is not { } place) return;
            // The sides of a rectangle lie like those of the picture.
            var right = _camera.View.Right;
            draft.AreaRotation = MathF.Atan2(right.Z, right.X) * 180f / MathF.PI;
            draft.PullTo(place);
            Changed?.Invoke();
        }

        // With Alt the next road is like the one that it goes on from, a lane goes together with its place, a road is
        // bent by its Spine, or those in a rectangle are not selected any more. With Ctrl everything only takes away.
        // With Shift the slope is kept, or the roads in a rectangle are selected as well. What the pointer is at can
        // be another thing then.
        public void Keep(KeyModifiers keys)
        {
            if (Scene is not DraftScene draft) return;
            var (isAlike, isDeleting, isStraight) = (keys.HasFlag(KeyModifiers.Alt),
                draft.IsBulldozing || keys.HasFlag(KeyModifiers.Control), keys.HasFlag(KeyModifiers.Shift));
            if ((draft.KeepsTemplate, draft.IsDeleting, draft.KeepsSlope) == (isAlike, isDeleting, isStraight))
                return;

            (draft.KeepsTemplate, draft.IsClosing, draft.IsBending) = (isAlike, isAlike, isAlike);
            (draft.IsDeleting, draft.KeepsSlope) = (isDeleting, isStraight);
            draft.SelectType = isStraight ? SelectType.Additional
                : isAlike ? SelectType.Subtractive : SelectType.Clean;
            if (_isPulling && _isDragging) PullTo();
            else if (_pressed == PointerUpdateKind.Other && IsPointerOver) Hover();
            Changed?.Invoke();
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
            if (_isPulling && e.InitialPressMouseButton != MouseButton.Left) return;
            var isClick = !_isDragging && !_isPulling;
            if (_held != null) Scene.EndTurn();
            if (_isPulling) isClick = (Scene as DraftScene)?.EndPull() == true;
            _camera.EndDrag();
            var pressed = _pressed;
            (_pressed, _held) = (PointerUpdateKind.Other, null);
            (_isDragging, _isPulling, _isRotating) = (false, false, false);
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

        // The next road starts somewhere else, and what is dragged goes back. When there was nothing to end, the bulldozer
        // is put away, or roads are selected instead of drawn, and when that is so already, none is selected any more.
        public void Stop()
        {
            var wasPulling = _isPulling;
            EndGesture();
            if (Scene is not BrushScene scene) return;
            if (!wasPulling && Scene is DraftScene { IsBulldozing: true } bulldozed) bulldozed.IsBulldozing = false;
            else if (!wasPulling && Scene is DraftScene { IsSelecting: false, Manipulator: { Step: TdlStep.Idle } } draft)
                draft.Line = null;
            else if (!wasPulling) scene.Stop();
            Refresh();
        }

        // Whatever the pointer does until its button is let go, it has no meaning any more.
        private void EndGesture()
        {
            if (_held != null) Scene.CancelTurn();
            if (_isPulling) (Scene as DraftScene)?.Stop();
            _camera.EndDrag();
            (_pressed, _held) = (PointerUpdateKind.Other, null);
            (_isDragging, _isPulling, _isRotating) = (false, false, false);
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
            _camera.Zoom(MathF.Pow(ZoomStep, (float)e.Delta.Y), ToHold(e.GetPosition(this)));
            FollowView();
        }

        // The pointer stays, but there may be another place under it now.
        private void FollowView()
        {
            if (_held != null && _isDragging) Turn(_held);
            else if (_isPulling && _isDragging) PullTo();
            else if (_pressed == PointerUpdateKind.Other && IsPointerOver) Hover();
            InvalidateVisual();
        }

        // No point is taken hold of while roads are selected.
        private Node FindNode() => Scene is DraftScene { IsSelecting: true } ? null : Scene.Nodes
            .Where(node => IsAhead(node.Position))
            .Select(node => (Node: node, Distance: Point.Distance(ToScreen(node.Position), _pointer)))
            .Where(each => each.Distance < NodeReach)
            .OrderBy(each => each.Distance)
            .Select(each => each.Node).FirstOrDefault();

        // Keys --------------------
        // They come from the window, so that they work after a click beside the ground. False if a key means nothing.
        public bool Press(Key key)
        {
            if (key == Key.F)
            {
                ResetView();
                FollowView();
                return true;
            }

            if (GetDirection(key) == Vector2.Zero && GetTurn(key) == 0f) return false;
            _keys.Add(key);
            if (_isMoving) return true;

            (_isMoving, _time) = (true, null);
            RequestFrame();
            return true;
        }

        public void Release(Key key) => _keys.Remove(key);
        public void ReleaseKeys() => _keys.Clear();

        private void RequestFrame() => TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Move);

        // Until all keys are let go. The first frame only starts the clock.
        private void Move(TimeSpan time)
        {
            _isMoving = _keys.Count > 0;
            if (!_isMoving) return;

            var seconds = _time is { } last ? MathF.Min((float)(time - last).TotalSeconds, LongestFrame) : 0f;
            _time = time;
            var direction = _keys.Aggregate(Vector2.Zero, (sum, key) => sum + GetDirection(key));
            // Seen from farther away, the same key crosses more of the ground.
            if (direction != Vector2.Zero)
                _camera.Move(Vector2.Normalize(direction) * (_camera.VisibleSize.Y * MoveSpeed * seconds));
            _camera.Rotate(_keys.Sum(GetTurn) * TurnSpeed * seconds, 0f);

            FollowView();
            RequestFrame();
        }

        private static Vector2 GetDirection(Key key) => key switch
        {
            Key.A or Key.Left => -Vector2.UnitX,
            Key.D or Key.Right => Vector2.UnitX,
            Key.S or Key.Down => -Vector2.UnitY,
            Key.W or Key.Up => Vector2.UnitY,
            _ => Vector2.Zero,
        };

        private static float GetTurn(Key key) => key switch
        {
            Key.Q => -1f,
            Key.E => 1f,
            _ => 0f,
        };
    }
}
