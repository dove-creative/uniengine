using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem;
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
    // is there already. They can also branch off some lanes of that one, which are picked first. Everything that is
    // done here is a text of TDL, whether it comes from the mouse or was typed. So all of it can be read, copied and
    // undone in the same way.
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
        public bool CanDraw => PointedLane != null || Brush.CanDraw;
        public Vector2 Start => Brush.Next?.Start ?? Picked?.Position ?? End;
        public Vector2 End => Pointed.Position;
        // Whether the pointer is on a road, or at a point of one.
        public bool IsOnRoad => Pointed.Node is { IsIsolated: false } || Pointed.Segment != null;
        // The Avenue or the Junction that a click would erase, and the ground that it has.
        public object Erased { get; private set; }
        public IReadOnlyList<Area> ErasedGround =>
            (Erased is Junction junction ? Designs.GetDesign(junction) : Designs.GetDesign((Avenue)Erased))?.Pavement
            ?? Array.Empty<Area>();
        // From the Spine of the next road to the left and the right edge of its pavement.
        public (float Left, float Right) Sides => new TemplateSketch(Brush.Next?.Template ?? Template).Pavement;

        // Lanes
        // Those from which the next road branches off, or null.
        public LanePick Picked => Brush.Lanes;
        // The one that a click would pick or let go of, and where on its road.
        public (Avenue Avenue, Lane Lane, float Along)? PointedLane { get; private set; }
        // The ends of lanes that have nothing to go on into. One on the Spine has the point of its road there.
        public IReadOnlyList<(Avenue Avenue, Lane Lane, float Along, Vector2 Place)> FreeLanes => Avenues
            .SelectMany(avenue => avenue.Lanes
                .Where(lane => MathF.Abs(avenue.Spine.GetPlace(lane.Start).Side) >= SpineReach)
                .SelectMany(lane => new[] { (Node: lane.End, lane.Next), (Node: lane.Start, Next: lane.Previous) }
                    .Where(end => end.Next.Count == 0)
                    .Select(end => (avenue, lane, avenue.Spine.GetPlace(end.Node).Along, end.Node.Position))))
            .ToArray();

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
        // So near to the Spine, all of the road is meant and not one of its lanes.
        public const float SpineReach = 0.75f;
        // So near to an end of a road, its lanes are picked there.
        private const float EndReach = 4f;
        // So near to the free end of a lane, it is meant even where a Junction lies.
        private const float FreeReach = 1f;
        // So far along the road from the picked lanes, another one is picked together with them.
        private const float PickReach = 10f;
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
            var crossing = Junctions.FirstOrDefault(junction => LiesOn(Designs.GetDesign(junction)));
            Erased = Tool != DraftTool.Erase ? null
                : crossing ?? (object)Avenues.FirstOrDefault(avenue => LiesOn(Designs.GetDesign(avenue)));
            PointedLane = node == null ? FindLane(place, crossing != null) : null;
            Pointed = node != null ? new Detection<Vector2>(node.Position, node)
                : PointedLane != null ? new Detection<Vector2>(place)
                : Avenues.Select(avenue => FindOn(avenue, place)).Where(each => each.HasValue)
                    .OrderBy(each => Vector2.Distance(each.Value.Position, place)).FirstOrDefault()
                ?? new Detection<Vector2>(place);
            Brush.Creator.Update();

            bool LiesOn(Design design) => design != null && design.Pavement.Any(area => area.Contains(place));
        }

        // Nobody points more exactly than this, and the texts stay easy to read.
        private static Vector2 Round(Vector2 place) => new(MathF.Round(place.X, 1), MathF.Round(place.Y, 1));

        // Null when the place does not lie on the road.
        private Detection<Vector2>? FindOn(Avenue avenue, Vector2 place)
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
            return along < start ? Meet(from)
                : along > start + avenue.Spine.Length ? Meet(to)
                : new Detection<Vector2>(from.Position + way * along, segment: line);

            // Where the road branches off another one, both meet at the point of that one.
            Detection<Vector2>? Meet(INode<Vector2> end)
            {
                var point = end is Node ? end : Junctions.Select(Editor.FindPoints)
                    .FirstOrDefault(points => points.Contains(end))?[0];
                return point == null ? null : new Detection<Vector2>(point.Position, point);
            }
        }

        // From the Spine to the left and the right edge of the pavement of a road that is there.
        public static (float Left, float Right) GetSides(Avenue avenue)
        {
            var lanes = avenue.Lanes.Select(lane => (avenue.Spine.GetPlace(lane.Start).Side, lane.Width)).ToArray();
            return (lanes.Min(lane => lane.Side - lane.Width / 2f) - avenue.Shoulder,
                lanes.Max(lane => lane.Side + lane.Width / 2f) + avenue.Shoulder);
        }

        // Lanes --------------------
        // Null when no lane is meant at the place. As soon as some are picked, only those of the same road are.
        private (Avenue, Lane, float)? FindLane(Vector2 place, bool isCovered)
        {
            if (Tool != DraftTool.Create || IsDrawing) return null;
            foreach (var free in FreeLanes.OrderBy(each => Vector2.Distance(each.Place, place)).Take(1))
                if (Vector2.Distance(free.Place, place) <= FreeReach
                    && (Picked == null || Picked.Avenue == free.Avenue)) return (free.Avenue, free.Lane, free.Along);
            if (isCovered) return null;

            foreach (var avenue in Picked != null ? new[] { Picked.Avenue } : Avenues)
            {
                var (spine, length) = (avenue.Spine, avenue.Spine.Length);
                var (offset, way) = (place - spine.GetPosition((0f, 0f)), spine.GetDirection(0f));
                var along = Vector2.Dot(offset, way);
                var side = Vector2.Dot(offset, new Vector2(way.Y, -way.X));
                var (left, right) = GetSides(avenue);
                if (along < 0f || along > length || side < left || side > right) continue;
                if (Picked == null && MathF.Abs(side) < SpineReach) continue;

                // The shoulder belongs to the lane beside it, and a gap between two lanes to none.
                var reach = MathF.Min(side - left, right - side) <= avenue.Shoulder ? avenue.Shoulder + 0.01f : 0.01f;
                var found = avenue.Lanes.FirstOrDefault(lane => GetGap(lane) <= reach);
                if (found == null) continue;
                return (avenue, found, along < EndReach ? 0f : along > length - EndReach ? length : along);

                float GetGap(Lane lane) => MathF.Abs(side - spine.GetPlace(lane.Start).Side) - lane.Width / 2f;
            }

            return null;
        }

        // The first one, or one more together with all that lie between. Outer ones can be taken out again.
        private bool Pick()
        {
            var (avenue, lane, along) = PointedLane.Value;
            if (Picked is not { } pick || pick.Avenue != avenue || MathF.Abs(pick.Along - along) > PickReach)
            {
                Brush.Lanes = new LanePick(avenue, along, lane);
                return true;
            }

            var order = avenue.Lanes.OrderBy(each => avenue.Spine.GetPlace(each.Start).Side).ToList();
            var index = order.IndexOf(lane);
            var (first, last) = (order.IndexOf(pick.Lanes[0]), order.IndexOf(pick.Lanes[^1]));
            if (index == first && index == last) Brush.Lanes = null;
            else
            {
                (first, last) = index == first ? (first + 1, last) : index == last ? (first, last - 1)
                    : (Math.Min(first, index), Math.Max(last, index));
                Brush.Lanes = new LanePick(
                    avenue, pick.Along, order.Skip(first).Take(last - first + 1).ToArray());
            }

            return true;
        }

        // Tools --------------------
        // Does what the tool is for, where the pointer is.
        public bool Click() => Tool switch
        {
            DraftTool.Create => PointedLane != null ? Pick() : Put(),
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
                var start = Picked == null ? "" : FormattableString.Invariant(
                    $"{Editor.GetName(GetLine(Picked.Avenue))}의 {Picked.Along} m에서 차선 {Picked.Lanes.Count}개로 ");
                _refusals.Add((Editor.Sentences.Count,
                    FormattableString.Invariant($"-- 안 됨: {start}({_pointer.X}, {_pointer.Y})")));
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
        // needs. Those that have branched off it stay.
        private bool Erase()
        {
            if (Erased is Junction junction)
                return Run($"SINGLE DROP {string.Join(", ", Editor.FindPoints(junction).Select(Editor.GetName))}");

            var line = GetLine((Avenue)Erased);
            var roads = Avenues.Select(GetLine).ToArray();
            var ends = new INode<Vector2>[] { line.From, line.To }
                .Where(point => point is not ISegmentPin pin || roads.Contains(pin.AnchorSegment));
            var attached = Editor.FindAttached(line);
            var things = ends.Concat(attached).Where(point => point.Segments.All(other => other == line))
                .Prepend<object>(line);
            return Drop(things, attached.Any(point => point.Segments.Any()));
        }

        public bool EraseAll()
        {
            Stop();
            return !IsEmpty && Drop(Things);
        }

        private bool Drop(IEnumerable<object> things, bool isSingle = false) =>
            Run($"{(isSingle ? "SINGLE " : "")}DROP {string.Join(", ", things.Select(Editor.GetName))}");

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
