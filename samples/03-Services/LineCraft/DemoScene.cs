using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using Segment = BlackThunder.GeoSystem.Geometry.Solid.Segment;

namespace BlackThunder.UniEngine.Samples.LineCraft
{
    // What makes the window. The last one is written as text while the sample runs.
    internal enum WindowRule
    {
        Grid,
        Frame,
        Text,
    }

    // A bent beam above and a window below. Only Nodes, points and settings are changed here, and the structures follow
    // on their own.
    internal class DemoScene : IDisposable
    {
        // Front --------------------
        // Beam
        public Line Beam { get; }
        public IReadOnlyList<Node> BeamNodes { get; }
        public Structure BeamStructure { get; }

        // Window
        public Line Across { get; }
        public Line Up { get; }
        // Both lines start at the first one.
        public IReadOnlyList<Node> WindowNodes { get; }
        public Structure Window { get; }
        // The first text: panes of another kind below and above the rail, where only every second post goes on.
        public const string WindowText =
            "DEFINE h AS baselines['horizontal']\n"
            + "DEFINE v AS baselines['vertical']\n"
            + "DEFINE beam AS square(0.1)\n"
            + "DEFINE top AS blueprints['window_top']\n"
            + "DEFINE bottom AS blueprints['window_bottom']\n"
            + "\n"
            + "SHAPE beam m FROM h, v\n"
            + "DIVIDE m\n"
            + "    FROM h.points x, v.points y\n"
            + "    DROP x.index % 2 != 0\n"
            + "        AND y.index BETWEEN 1 AND last\n"
            + "\n"
            + "-- one pane for each cell\n"
            + "FILL bottom AT y.index BETWEEN first AND 1\n"
            + "    FROM m\n"
            + "FILL top AT y.index BETWEEN 1 AND last\n"
            + "    FROM m\n";
        // Their numbers also choose the color.
        public const int TopMaterial = 1;
        public const int BottomMaterial = 2;

        // Mesh
        public Model Model { get; } = new();
        public MeshBuffer Mesh { get; } = new();
        // How many bars and panes the last edit has made or changed.
        public int ChangedBars { get; private set; }

        // Internal
        // How near a point can come to an end of its line.
        private const float Margin = 0.15f;
        private const float BlockMargin = 0.03f;
        private static readonly Rule _gridRule = new GridRule(
            new BeamRule(Section.Rectangle(0.06f, 0.07f)), new BeamRule(Section.Rectangle(0.1f, 0.08f)));
        private static readonly Rule _frameRule = new FrameRule();
        private static readonly Dictionary<string, Rule> _panes = new()
        {
            ["window_top"] = new PanelRule(0.02f, TopMaterial),
            ["window_bottom"] = new PanelRule(0.02f, BottomMaterial),
        };
        private readonly List<IDisposable> _segments = new();
        private readonly HashSet<Element> _known = new();
        private readonly HashSet<Element> _changed = new();


        // Content --------------------
        // Construction
        public DemoScene()
        {
            BeamNodes = CreateNodes((-1f, 5f, 4f), (-1f, 5f, 0f), (6f, 5f, 0f));
            var route = new Route<Vector3, Quaternion>();
            route.Append(new SegmentView(CreateSegment(BeamNodes[0], BeamNodes[1]), true));
            route.Append(new SegmentView(CreateSegment(BeamNodes[1], BeamNodes[2]), true));
            _segments.Add(route);
            Beam = new Line(route);
            Beam.Divide(11);

            WindowNodes = CreateNodes((0f, 0f, 0f), (7f, 0f, 0f), (0f, 3f, 0f));
            Across = new Line(CreateSegment(WindowNodes[0], WindowNodes[1]));
            Across.Divide(7);
            Up = new Line(CreateSegment(WindowNodes[0], WindowNodes[2]));
            Up.AddPoint(new Location(0.5f, isForward: false));

            BeamStructure = new Structure(
                Model, new BeamRule(CreateBeamSection(), Corner.Block(BlockMargin)), Beam);
            Window = new Structure(Model, _gridRule, ("horizontal", Across), ("vertical", Up));
            Refresh();
        }

        private static Node[] CreateNodes(params (float X, float Y, float Z)[] positions) =>
            positions.Select(each => new Node(new Vector3(each.X, each.Y, each.Z))).ToArray();

        private Segment CreateSegment(Node from, Node to)
        {
            var segment = new Segment(from, to);
            _segments.Add(segment);
            return segment;
        }

        private static Section CreateBeamSection() => new(
            new Vector2(-0.16f, -0.2f), new Vector2(0.16f, -0.2f), new Vector2(0.16f, -0.14f),
            new Vector2(0.04f, -0.14f), new Vector2(0.04f, 0.14f), new Vector2(0.16f, 0.14f),
            new Vector2(0.16f, 0.2f), new Vector2(-0.16f, 0.2f), new Vector2(-0.16f, 0.14f),
            new Vector2(-0.04f, 0.14f), new Vector2(-0.04f, -0.14f), new Vector2(-0.16f, -0.14f));

        // Edit --------------------
        public void Move(Node node, Vector3 position) => Edit(() => node.Position = position);

        // The point keeps counting the way it did: from the start or the end, by length or by rate.
        public void Move(ActualPoint point, float distance) => Edit(() =>
        {
            var (length, location) = (point.Line.Length, point.Location);
            var way = Clamp(point.Line, distance);
            if (!location.IsForward) way = length - way;
            if (location.Kind == LocationKind.Rate) way /= length;

            point.Location = new Location(way, location.Kind, location.IsForward);
        });

        public void AddPoint(Line line, float distance) =>
            Edit(() => line.AddPoint(new Location(Clamp(line, distance))));

        public void Remove(ActualPoint point) => Edit(point.Dispose);

        // On a line that is too short for both margins, the point goes to its middle.
        private static float Clamp(Line line, float distance)
        {
            var margin = Math.Min(Margin, line.Length / 2f);
            return Math.Clamp(distance, margin, line.Length - margin);
        }

        // The other Rule starts with the same lines and points.
        public void SetRule(WindowRule rule)
        {
            if (rule == WindowRule.Text) TryUseText(WindowText, out _);
            else Edit(() => Window.Blueprint.Rule = rule == WindowRule.Frame ? _frameRule : _gridRule);
        }

        // The window stays as it is when the text has a mistake.
        public bool TryUseText(string text, out string error)
        {
            string message = null;
            Edit(() =>
            {
                var previous = Window.Blueprint.Rule;

                try
                {
                    Window.Blueprint.Rule = new SdlRule(text, _panes);
                }
                catch (SdlException exception)
                {
                    // The names of lines and blueprints are only looked up when the old contents are gone.
                    message = exception.Message;
                    if (Window.Blueprint.Rule != previous) Window.Blueprint.Rule = previous;
                }
            });
            error = message;

            return error == null;
        }

        public void SetBlock(bool isBlock) => Edit(() =>
            BeamStructure.Blueprint.Shapes[0].Corner = isBlock ? Corner.Block(BlockMargin) : Corner.Mitered);

        private void Edit(Action edit)
        {
            _changed.Clear();
            edit();
            Refresh();
        }

        private void Refresh()
        {
            _known.RemoveWhere(bar => bar.IsDisposed);
            foreach (var bar in Model.Elements.Where(_known.Add))
            {
                _changed.Add(bar);
                bar.EventHub.Connect(this).OnUpdated(() => _changed.Add(bar));
            }

            ChangedBars = _changed.Count(bar => !bar.IsDisposed);
            Mesh.Clear();
            Model.WriteTo(Mesh);
        }

        // Query --------------------
        // The bars of the window that run beside one of its lines. Some Rules leave them to children.
        public Shape[] GetBars(Line line) =>
            FindShapes(Window.Blueprint).Where(shape => shape.Line.Parent == line).ToArray();

        public Shape[] GetPanes() => FindShapes(Window.Blueprint).Where(shape => shape.Material > 0).ToArray();

        private static IEnumerable<Shape> FindShapes(Blueprint blueprint) =>
            blueprint.Shapes.Concat(blueprint.Children.SelectMany(FindShapes));

        // What can be dragged and removed: not the ends and corners, which belong to Nodes.
        public static ActualPoint[] GetPoints(Line line) =>
            line.Points.OfType<ActualPoint>().Where(point => point.Origin == PointOrigin.Added).ToArray();

        // Lifetime
        public void Dispose()
        {
            Model.Dispose();
            foreach (var line in new[] { Beam, Across, Up }) line.Dispose();
            foreach (var segment in _segments) segment.Dispose();
            foreach (var node in BeamNodes.Concat(WindowNodes)) node.Dispose();
        }
    }
}
