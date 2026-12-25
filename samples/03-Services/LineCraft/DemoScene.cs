using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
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

    // A bent beam above and a window below. Their axes are lines in an editor of GDL, so that dragging and typing are
    // the same sentences, and the structures follow on their own.
    internal class DemoScene : IDisposable
    {
        // Front --------------------
        // Axes
        public GdlEditor<Vector3> Editor { get; } = new(new SolidGdlSpace());
        public const string AcrossName = "horizontal";
        public const string UpName = "vertical";
        public const string BeamName = "beam";
        // Where the sample starts. Both lines of the window share the corner.
        public const string AxesText =
            "DEFINE point corner AS (0, 0, 0)\n"
            + "DEFINE line horizontal FROM corner, (7, 0, 0)\n"
            + "DEFINE line vertical FROM corner, (0, 3, 0)\n"
            + "DEFINE points posts ON horizontal INTO 7\n"
            + "DEFINE point rail ON vertical AT 0.5 FROM last\n"
            + "DEFINE line beam FROM (-1, 5, 4), (-1, 5, 0), (6, 5, 0)\n"
            + "DEFINE points b1 ON l1 INTO 4\n"
            + "DEFINE points b2 ON l2 INTO 7\n";

        // Beam
        public Line Beam => _lines[BeamName];
        public Structure BeamStructure { get; }

        // Window
        public Line Across => _lines[AcrossName];
        public Line Up => _lines[UpName];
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
        private readonly GdlLines _lines;
        private readonly HashSet<Element> _known = new();
        private readonly HashSet<Element> _changed = new();
        // Whether the last text is the one of the drag that goes on.
        private bool _isDragging;


        // Content --------------------
        // Construction
        public DemoScene()
        {
            Editor.Run(AxesText);
            _lines = new GdlLines(Editor, AcrossName, UpName, BeamName);
            BeamStructure = new Structure(
                Model, new BeamRule(CreateBeamSection(), Corner.Block(BlockMargin)), Beam);
            Window = new Structure(Model, _gridRule, (AcrossName, Across), (UpName, Up));
            Refresh();
        }

        private static Section CreateBeamSection() => new(
            new Vector2(-0.16f, -0.2f), new Vector2(0.16f, -0.2f), new Vector2(0.16f, -0.14f),
            new Vector2(0.04f, -0.14f), new Vector2(0.04f, 0.14f), new Vector2(0.16f, 0.14f),
            new Vector2(0.16f, 0.2f), new Vector2(-0.16f, 0.2f), new Vector2(-0.16f, 0.14f),
            new Vector2(-0.04f, 0.14f), new Vector2(-0.04f, -0.14f), new Vector2(-0.16f, -0.14f));

        // Axes --------------------
        // Everything goes by the names that it has in the sentences.
        public void Move(string node, Vector3 position) => Drag($"MOVE {node} TO {Editor.Space.Write(position)}");

        // There is no sentence yet that moves an attached point along its line, so another one takes its place.
        public void Slide(string point, string axis, float distance)
        {
            var isForward = ((ISegmentPin)Editor.Find(point)[0]).Location.IsForward;
            Drag($"DROP {point} DEFINE point {point} {WritePlace(axis, distance, isForward)}");
        }

        public void AddPoint(string axis, float distance)
        {
            var number = 1;
            while (Editor.Find($"n{number}").Count > 0) number++;
            Edit(() => Editor.Run($"DEFINE point n{number} {WritePlace(axis, distance)}"));
        }

        public void Remove(string point) => Edit(() => Editor.Run($"DROP {point}"));
        public void Undo() => Edit(() => Editor.Undo());

        // Nothing of the text is done when it has a mistake.
        public bool TryRun(string text, out string error)
        {
            string message = null;
            Edit(() =>
            {
                try { Editor.Run(text); }
                catch (GdlException exception) { message = exception.Message; }
            });
            error = message;

            return error == null;
        }

        // As long as a drag goes on, each step of it replaces the one before, and is drawn together with that.
        private void Drag(string text)
        {
            var isFirst = !_isDragging;
            Edit(() =>
            {
                using var window = Window.Edit();
                using var beam = BeamStructure.Edit();
                if (!isFirst) Editor.Undo();
                Editor.Run(text);
            });
            _isDragging = true;
        }

        public void EndDrag() => _isDragging = false;

        // An axis can go over several lines, and the point is attached to one of them.
        private string WritePlace(string axis, float distance, bool isForward = true)
        {
            var way = Editor.FindWay(axis);
            var i = 0;
            while (i < way.Count - 1 && distance > way[i].Source.Length) distance -= way[i++].Source.Length;

            // On a line that is too short for both margins, the point goes to its middle.
            var (line, length) = (way[i].Source, way[i].Source.Length);
            var margin = Math.Min(Margin, length / 2f);
            distance = Math.Clamp(distance, margin, length - margin);
            if (way[i].IsForward != isForward) distance = length - distance;

            var end = isForward ? "" : " FROM last";
            return FormattableString.Invariant($"ON {GetName(line)} AT {distance:0.###}{end}");
        }

        // Rules and settings --------------------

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
            _isDragging = false;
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
        // What a thing of the editor is called in the sentences. A bundle that it belongs to does not count.
        public string GetName(object thing) =>
            Editor.Names.FirstOrDefault(name => Editor.Find(name) is { Count: 1 } things && things[0] == thing);

        // The Nodes of an axis, in the order of its way.
        public IReadOnlyList<Node> GetNodes(string axis) => Editor.FindWay(axis)
            .SelectMany(view => view.IsForward
                ? new[] { view.Source.From, view.Source.To }
                : new[] { view.Source.To, view.Source.From })
            .OfType<Node>().Distinct().ToArray();

        // Lines that somebody has written but no structure uses.
        public IReadOnlyList<Segment> GetOtherLines()
        {
            var used = _lines.SelectMany(each => Editor.FindWay(each.Name)).Select(view => (Segment)view.Source);
            return Editor.Names.SelectMany(Editor.Find).OfType<Segment>().Except(used).ToArray();
        }

        // The bars of the window that run beside one of its lines. Some Rules leave them to children.
        public Shape[] GetBars(Line line) =>
            FindShapes(Window.Blueprint).Where(shape => shape.Line.Parent == line).ToArray();

        public Shape[] GetPanes() => FindShapes(Window.Blueprint).Where(shape => shape.Material > 0).ToArray();

        private static IEnumerable<Shape> FindShapes(Blueprint blueprint) =>
            blueprint.Shapes.Concat(blueprint.Children.SelectMany(FindShapes));

        // What is attached to the line: not the ends and corners, which belong to Nodes.
        public static PinnedPoint[] GetPoints(Line line) => line.Points.OfType<PinnedPoint>().ToArray();

        // Lifetime
        public void Dispose()
        {
            Model.Dispose();
            _lines.Dispose();

            // The editor only ends what was dropped. Lines let go of their points first.
            var things = Editor.Names.SelectMany(Editor.Find).Distinct().ToArray();
            Editor.Dispose();
            foreach (IDisposable thing in things.OrderBy(thing => thing is not Segment)) thing.Dispose();
        }
    }
}
