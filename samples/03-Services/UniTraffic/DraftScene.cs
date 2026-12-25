using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // What a click or a drag on a draft does.
    internal enum DraftTool
    {
        Create,
        Move,
        Erase,
    }

    // Empty ground, on which straight roads are drawn from point to point, and also from and to the middle of one that
    // is there already. Everything that is done here is a text of TDL, whether it comes from the mouse or was typed.
    // So all of it can be read, copied and undone in the same way.
    internal class DraftScene : BrushScene
    {
        // Front --------------------
        public override Vector2 Size => new(110f, 64f);
        public override bool CanTurn => Tool == DraftTool.Move;

        // The next road starts somewhere else after another tool was used.
        public DraftTool Tool
        {
            get => _tool;
            set
            {
                if (_tool == value) return;
                Stop();
                (_tool, Erased) = (value, null);
            }
        }

        // The next road
        public Template Template => Brush.Template;
        public bool IsDrawing => Brush.Creator.AnchorNode != null;
        // Whether a click where the pointer is now does something.
        public bool CanDraw => Brush.CanDraw;
        public Vector2 Start => Brush.Creator.AnchorNode?.Position ?? End;
        public Vector2 End => Pointed.Position;
        // Whether the pointer is on a road, or at a point of one.
        public bool IsOnRoad => Pointed.Node is { IsIsolated: false } || Pointed.Segment != null;
        // The Avenue or the Junction that a click would erase, and the ground that it has.
        public object Erased { get; private set; }
        public IReadOnlyList<Area> ErasedGround =>
            (Erased is Junction junction ? Designs.GetDesign(junction) : Designs.GetDesign((Avenue)Erased))?.Pavement
            ?? Array.Empty<Area>();
        // From the Spine to the left and the right edge of the pavement.
        public (float Left, float Right) Sides => new TemplateSketch(Template).Pavement;

        // Texts
        // All that was done. Clicks that were refused are comments, because they are what one wants to know about.
        public string Text => string.Join("\n", Editor.Sentences.SelectMany((sentence, i) =>
            _refusals.Where(each => each.Count == i).Select(each => each.Text).Append(sentence))
            .Concat(_refusals.Where(each => each.Count >= Editor.Sentences.Count).Select(each => each.Text)));
        public bool IsEmpty => Things.Count == 0;
        public bool CanUndo => Editor.CanUndo;
        // Why the last text was not run, or null.
        public string Error { get; private set; }
        // Raised after each text and each Undo.
        public event Action Edited;

        // The kinds of roads that are there at first.
        public static IReadOnlyList<Template> Templates { get; } = new[]
        {
            Create(-0.5f, 0.5f), Create(-1.5f, -0.5f, 0.5f, 1.5f), Create(0f),
        };

        // Internal --------------------
        // The name of the template that the next road gets. A text can give it to another one as well.
        private const string Now = "now";
        private const int UndoLimit = 100;
        private DraftTool _tool;
        // Before it goes to the line of a road.
        private Vector2 _pointer;
        // With the number of sentences that were there before.
        private readonly List<(int Count, string Text)> _refusals = new();
        // The number of sentences after a click that has only put a first point.
        private int _startCount = -1;
        // The point that is dragged, and where it comes from.
        private (Node Node, Vector2 Place)? _dragged;


        // Content --------------------
        // Construction
        public DraftScene() : base(Templates[0])
        {
            Editor.Changed += Follow;
            Take(Templates[0]);
            // Without this one there would be no next road.
            Editor.HistoryLimit = 0;
            Editor.HistoryLimit = UndoLimit;
        }

        // The lanes on the left of the Spine come toward its start.
        private static Template Create(params float[] sides) => new(Shoulder, sides.Select(side =>
            new LaneData(side * LaneWidth, side < 0f ? Backward : Forward, LaneWidth)).ToArray());

        // After each text, wherever it comes from.
        private void Follow()
        {
            if (Editor.FindTemplate(Now) is { } template && template != Brush.Template) Brush.Template = template;
            _refusals.RemoveAll(each => each.Count > Editor.Sentences.Count);
            Erased = null;
            Refresh();
            Edited?.Invoke();
        }

        // Texts --------------------
        // Returns false when nothing of it was done.
        public bool Run(string text)
        {
            Error = null;
            try
            {
                Editor.Run(text);
            }
            catch (GdlException exception)
            {
                Error = exception.Message;
                Edited?.Invoke();
            }

            return Error == null;
        }

        public bool Undo()
        {
            Error = null;
            return Editor.Undo();
        }

        // The kind of the next road.
        public void Take(Template template) => Run($"DEFINE template {Now} AS {template}");

        // Drawing --------------------
        // The pointer is at a place, or at a point that is there already. On the pavement of a road it goes to the
        // line in the middle, and on a Junction to its point.
        public void Point(Vector2 place, Node node)
        {
            place = Round(place);
            _pointer = node?.Position ?? place;
            // A Junction reaches a little under its roads, and comes first there.
            Erased = Tool != DraftTool.Erase ? null
                : Junctions.FirstOrDefault(junction => LiesOn(Designs.GetDesign(junction)))
                    ?? (object)Avenues.FirstOrDefault(avenue => LiesOn(Designs.GetDesign(avenue)));
            Pointed = node != null ? new Detection<Vector2>(node.Position, node)
                : Avenues.Select(avenue => FindOn(avenue, place)).Where(each => each.HasValue)
                    .OrderBy(each => Vector2.Distance(each.Value.Position, place)).FirstOrDefault()
                ?? new Detection<Vector2>(place);
            Brush.Creator.Update();

            bool LiesOn(Design design) => design != null && design.Pavement.Any(area => area.Contains(place));
        }

        // Nobody points more exactly than this, and the texts stay easy to read.
        private static Vector2 Round(Vector2 place) => new(MathF.Round(place.X, 1), MathF.Round(place.Y, 1));

        // Null when the place does not lie on the road.
        private static Detection<Vector2>? FindOn(Avenue avenue, Vector2 place)
        {
            var line = GetLine(avenue);
            var (from, to) = ((INode<Vector2>)line.From, (INode<Vector2>)line.To);
            var length = Vector2.Distance(from.Position, to.Position);
            var way = (to.Position - from.Position) / length;
            var along = Vector2.Dot(place - from.Position, way);
            var side = Vector2.Dot(place - from.Position, new Vector2(way.Y, -way.X));
            var (left, right) = GetSides(avenue);
            if (along < 0f || along > length || side < left || side > right) return null;

            // Before the Avenue begins or behind its end lies a Junction.
            var start = Vector2.Distance(from.Position, avenue.Spine.GetPosition((0f, 0f)));
            return along < start ? new Detection<Vector2>(from.Position, from)
                : along > start + avenue.Spine.Length ? new Detection<Vector2>(to.Position, to)
                : new Detection<Vector2>(from.Position + way * along, segment: line);
        }

        // From the Spine to the left and the right edge of the pavement of a road that is there.
        public static (float Left, float Right) GetSides(Avenue avenue)
        {
            var lanes = avenue.Lanes.Select(lane => (avenue.Spine.GetPlace(lane.Start).Side, lane.Width)).ToArray();
            return (lanes.Min(lane => lane.Side - lane.Width / 2f) - avenue.Shoulder,
                lanes.Max(lane => lane.Side + lane.Width / 2f) + avenue.Shoulder);
        }

        // Does what the tool is for, where the pointer is.
        public bool Click() => Tool switch
        {
            DraftTool.Create => Put(),
            DraftTool.Erase => Erased != null && Erase(),
            _ => false,
        };

        // A road that has come to another one ends there.
        private bool Put()
        {
            var isOnRoad = IsOnRoad;
            NetworkCreation<Vector2> creation = default;
            if (!CanDraw || !Brush.Creator.TryConfirm(out creation))
            {
                _refusals.Add((Editor.Sentences.Count,
                    FormattableString.Invariant($"-- 안 됨: ({_pointer.X}, {_pointer.Y})")));
                Edited?.Invoke();
                return false;
            }

            Error = null;
            _startCount = creation.Segment == null && creation.IsNewNode ? Editor.Sentences.Count : -1;
            if (creation.Segment != null && isOnRoad) Stop();
            return true;
        }

        // A first point that nothing came of is taken back, as if nobody had clicked.
        public override void Stop()
        {
            var isAlone = IsDrawing && _startCount == Editor.Sentences.Count;
            base.Stop();
            _startCount = -1;
            if (isAlone) Undo();
        }

        // Edit --------------------
        // A Junction goes alone, and its roads end where it has begun. A road goes with the points that no other line
        // needs.
        private bool Erase()
        {
            if (Erased is Junction junction)
                return Run($"SINGLE DROP {Editor.GetName(Editor.FindPoint(junction))}");

            var line = GetLine((Avenue)Erased);
            var points = new[] { line.From, line.To }.OfType<Node>()
                .Where(point => point.Segments.OfType<Segment>().All(other => other == line));
            return Drop(points.Prepend<object>(line));
        }

        public bool EraseAll()
        {
            Stop();
            return !IsEmpty && Drop(Things);
        }

        private bool Drop(IEnumerable<object> things) =>
            Run($"DROP {string.Join(", ", things.Select(Editor.GetName))}");

        // The roads follow at once. The way of the point is only one text in the end.
        protected override void Move(Node end, Vector2 position)
        {
            if (_dragged?.Node != end) _dragged = (end, end.Position);
            base.Move(end, Round(position));
        }

        public override void EndTurn()
        {
            if (_dragged is not { } dragged) return;
            _dragged = null;
            var (node, place) = (dragged.Node, dragged.Node.Position);
            if (place == dragged.Place) return;

            base.Move(node, dragged.Place);
            Run(FormattableString.Invariant($"MOVE {Editor.GetName(node)} TO ({place.X}, {place.Y})"));
        }
    }
}
