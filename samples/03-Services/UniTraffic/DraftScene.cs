using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
using BlackThunder.UniTraffic;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Empty ground, on which roads are drawn from point to point. What the pointer is at decides whether one
    // starts there, goes on from another road or from some lanes of it, or whether that road is changed. Everything
    // that is done here is a text of TDL, whether it comes from the mouse or was typed. So all of it can be read,
    // copied and undone in the same way.
    internal class DraftScene : BrushScene
    {
        // Front --------------------
        public override Vector2 Size => new(110f, 64f);
        // The pointer drags more here than points.
        public override bool CanTurn => false;

        // What the pointer would take hold of.
        public TdlHandle Handle => Manipulator.Handle;

        // The next road
        public Template Template => Manipulator.Template;
        // Whether it is like the one that it goes on from.
        public bool KeepsTemplate
        {
            get => Manipulator.KeepsTemplate;
            set => Manipulator.KeepsTemplate = value;
        }
        // The line that is chosen for the next road: straight, or a curve, which is pulled to a place that is clicked
        // before its end. Without one, nothing is drawn or changed, and whole roads are selected.
        public SpineType? Line
        {
            get => IsSelecting ? null : Manipulator.SpineType;
            set
            {
                if (value == Line && !IsBulldozing) return;
                if (IsBulldozing) (_isBulldozing, IsDeleting) = (false, false);
                if (value is { } type) Manipulator.SpineType = type;
                Manipulator.Mode = value == null ? TdlMode.Selection : TdlMode.Craft;
                LineChanged?.Invoke();
            }
        }
        public event Action LineChanged;
        public bool IsSelecting => Manipulator.Mode == TdlMode.Selection;
        // Whether each click deletes the whole road or Junction there at once, until this is off again. The line that
        // was chosen before comes back then, and choosing one ends it as well. LineChanged tells of both.
        public bool IsBulldozing
        {
            get => _isBulldozing;
            set
            {
                if (value == _isBulldozing) return;
                if (!value)
                {
                    Line = _lineBefore;
                    return;
                }

                if (Manipulator.Step != TdlStep.Idle) Stop();
                (_isBulldozing, _lineBefore) = (true, Line);
                Manipulator.Mode = TdlMode.Selection;
                // Nothing is selected, so that a click never takes more than what it is at.
                Manipulator.Cancel();
                IsDeleting = true;
                LineChanged?.Invoke();
            }
        }
        public bool AwaitsBend => Manipulator.AwaitsBend;
        public Vector2? Bend => Manipulator.Bend;
        public IReadOnlyList<Vector2> Way => Manipulator.NextSpine;
        public bool IsDrawing => Picked == null && Manipulator.Next != null;
        // Whether a click where the pointer is now does something.
        public bool CanDraw => Manipulator.CanClick;
        public Vector2 Start => Manipulator.Next?.Start ?? Picked?.Position ?? End;
        public Vector2 End => _pointed.Position;
        // Whether the pointer is on a road, or at a point of one.
        public bool IsOnRoad => _pointed.Node is { IsIsolated: false } || _pointed.Segment != null;
        // Whether a click takes away what is there.
        public bool IsDeleting
        {
            get => Manipulator.IsDeleting;
            set => Manipulator.IsDeleting = value;
        }
        // Whether a click at a lane takes it away with its place, so that the others close up.
        public bool IsClosing
        {
            get => Manipulator.IsClosing;
            set => Manipulator.IsClosing = value;
        }
        // Whether a drag at the Spine of a road bends it.
        public bool IsBending
        {
            get => Manipulator.IsBending;
            set => Manipulator.IsBending = value;
        }
        // Whether the next road goes straight on or turns by 45 degrees at a time, and so does what is dragged.
        public bool KeepsSlope { get; set; }
        // The Lane, the Avenue or the Junction that a click would delete, and all roads that would go together with
        // it or with the end of a drag. The ground of a Junction or of the roads has parts that lie on each other.
        public object Marked => Manipulator.Marked;
        public IReadOnlyList<Avenue> MarkedRoads => Manipulator.MarkedRoads;
        public IReadOnlyList<Junction> MarkedJunctions => Manipulator.MarkedJunctions;
        public IReadOnlyList<Vector2[]> MarkedGround => MarkedRoads.Select(road => Designs.GetDesign(road))
            .Concat(MarkedJunctions.Select(junction => Designs.GetDesign(junction)))
            .SelectMany(FindGround).ToArray();
        // From the Spine of the next road to the left and the right edge of its pavement.
        public (float Left, float Right) Sides =>
            new TemplateSketch(Manipulator.Next?.Template ?? Template).Pavement;

        // Selected roads
        public IReadOnlyList<Avenue> Selected => Manipulator.Selected;
        // The one that a click would select, or a drag would move.
        public Avenue PointedRoad => Manipulator.PointedRoad;
        // Corners and crossings between the roads are only selected and deleted.
        public IReadOnlyList<Junction> SelectedJunctions => Manipulator.SelectedJunctions;
        public Junction PointedJunction => Manipulator.PointedJunction;
        public IReadOnlyList<Vector2[]> GetGround(Junction junction) => FindGround(Designs.GetDesign(junction)).ToArray();
        // The rectangle that is dragged, and the roads that it has caught. Its sides are turned like the view.
        public (IReadOnlyList<Vector2> Corners, IReadOnlyList<Avenue> Roads)? Area => Manipulator.Area;
        public float AreaRotation
        {
            get => Manipulator.Selector.Rotation;
            set => Manipulator.Selector.Rotation = value;
        }
        // Whether a road is only caught when all of it lies in the rectangle.
        public bool IsEnclosing
        {
            get => Manipulator.Selector.IsEnclosing;
            set => Manipulator.Selector.IsEnclosing = value;
        }
        public SelectType SelectType
        {
            get => Manipulator.SelectType;
            set => Manipulator.SelectType = value;
        }

        // Lanes
        // Those from which the next road branches off, or null.
        public LanePick Picked => Manipulator.Lanes;
        // The one that a click would pick or let go of, and where on its road.
        public LanePick PointedLane => Manipulator.PointedLane;
        // Whether a click at a lane picks it.
        public bool IsPicking => !IsSelecting && Manipulator.Step is TdlStep.Idle or TdlStep.SelectLanes;
        // The ends of lanes that have nothing to go on into.
        public IReadOnlyList<(Avenue Avenue, Lane Lane, float Along, Vector2 Place)> FreeLanes => Avenues
            .SelectMany(avenue => avenue.Lanes
                .SelectMany(lane => new[] { (Node: lane.End, lane.Next), (Node: lane.Start, Next: lane.Previous) }
                    .Where(end => end.Next.Count == 0)
                    .Select(end => (avenue, lane, avenue.Spine.GetPlace(end.Node).Along, end.Node.Position))))
            .ToArray();

        // Roads that are there
        // The one that would get another lane or other shoulders, with the edges of its pavement as they would be.
        public (Avenue Road, Template Template)? Change => Manipulator.Change;
        public bool CanChange => Manipulator.CanChange;
        public bool IsPulling => Manipulator.Step == TdlStep.ModifyShoulder;
        // Whether the pointer has hold of anything.
        public bool IsHolding =>
            IsPulling || Manipulator.Step is TdlStep.Move or TdlStep.ModifySpine or TdlStep.SelectRoads;
        // The places that curved roads are pulled to, and the one that the pointer would take hold of.
        public IReadOnlyList<(Avenue Road, int Index, Vector2 Place)> Bends => Avenues.SelectMany(avenue =>
            (GetLine(avenue).ShaperEntry?.Handles ?? Array.Empty<ControlHandle<Vector2>>())
                .Select((handle, i) => (avenue, i, handle.Position))).ToArray();
        // The two points of a road, before anything is left out for a Junction.
        public static (Vector2 From, Vector2 To) GetEnds(Avenue avenue) =>
            (GetLine(avenue).From.Position, GetLine(avenue).To.Position);
        public (Avenue Road, int Index, Vector2 Place)? PointedBend =>
            _bend is { } bend && Handle == TdlHandle.Bend ? bend : null;
        // The road that is bent now, as it would be where the pointer is.
        public (Avenue Road, IReadOnlyList<Vector2> Spine, Vector2 Bend)? Bending => Manipulator.Bending;
        // The roads that are dragged, and how far. They lie there already, unless they cannot move at all.
        public (IReadOnlyList<Avenue> Roads, Vector2 Way)? Dragged =>
            Avenues.Where(avenue => Manipulator.Mover.Dragged.Contains(GetLine(avenue))).ToArray() is
                { Length: > 0 } roads ? (roads, Manipulator.Mover.Target - Manipulator.Mover.Origin) : null;
        public bool IsFollowing => Manipulator.Mover.IsFollowing;
        // The side of the road that the pointer is at, and how far along the road, while it would take hold of that or
        // has done so.
        public (Avenue Road, bool IsRight, float Along)? Edge =>
            _edge is { } edge && Avenues.Contains(edge.Road)
                && (IsPulling || Handle is TdlHandle.NewLane or TdlHandle.Shoulder) ? edge : null;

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
        // So near to an end of a road, its lanes are picked there.
        private const float EndReach = 4f;
        // So near to the free end of a lane, it is meant even where a Junction lies.
        private const float FreeReach = 1f;
        // So near to the Spine, all of the road is meant and not one of its lanes.
        public const float SpineReach = 0.75f;
        // The edge of a shoulder can be taken as far as this from it, and the place for another lane lies behind that.
        // Both are as wide on the screen at least.
        private const float EdgeReach = 0.4f;
        private const float NewLaneReach = 2f;
        private const float EdgeSize = 7f;
        private const float NewLaneSize = 22f;
        private const float BendSize = 10f;
        private bool _isBulldozing;
        private SpineType? _lineBefore;
        // How much of the ground one pixel shows where the pointer is.
        private float _scale;
        private (Avenue Road, bool IsRight, float Along)? _edge;
        private (Avenue Road, int Index, Vector2 Place)? _bend;
        // What the pointer is at, and where it is before it goes to the line of a road.
        private Detection<Vector2> _pointed;
        private Vector2 _pointer;
        // With the number of sentences that were there before.
        private readonly List<(int Count, string Text)> _refusals = new();
        // Where the rectangle finds the roads. Nothing moves by itself there, so the step can have any length.
        private readonly CollisionSpace2D _space;
        private const float SpaceStep = 1f;


        // Content --------------------
        // Construction
        public DraftScene() : this(CreateSpace()) { }

        private DraftScene(CollisionSpace2D space) : base(Templates[0], space)
        {
            _space = space;
            Editor.Changed += Follow;
            Manipulator.Mover.Snap = place => KeepsSlope && Manipulator.Align(place) is { } aligned
                ? RoundFinely(aligned) : Round(place);
            Take(Templates[0]);
            // Without this one there would be no next road.
            Editor.HistoryLimit = 0;
            Editor.HistoryLimit = UndoLimit;
        }

        private static CollisionSpace2D CreateSpace()
        {
            var space = new CollisionSpace2D();
            space.Connect(new CollisionAgency2DRapier());
            return space;
        }

        // The lanes on the left of the Spine come toward its start.
        private static Template Create(params float[] sides) => new(Shoulder, sides.Select(side =>
            new LaneData(side * LaneWidth, side < 0f ? Backward : Forward, LaneWidth)).ToArray());

        // After each text, wherever it comes from.
        private void Follow()
        {
            // The colliders have followed already, and are found where they are from now on.
            _space.Update(SpaceStep);
            if (Editor.FindTemplate(Now) is { } template && template != Template) Manipulator.Template = template;
            _refusals.RemoveAll(each => each.Count > Editor.Sentences.Count);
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
        public void Point(Vector2 place, Node node, float scale = 0f)
        {
            _scale = scale;
            var exact = place;
            place = Round(place);
            _pointer = node?.Position ?? place;
            // A Junction reaches a little under its roads.
            var crossing = Junctions.FirstOrDefault(junction => LiesOn(Designs.GetDesign(junction)));
            if (IsSelecting)
            {
                // All of the pavement is the road, and the Junction is what lies between the roads.
                (_edge, _bend) = (null, null);
                _pointed = Avenues.Select(avenue => FindOn(avenue, place)).Where(each => each is { Segment: not null })
                    .OrderBy(each => Vector2.Distance(each.Value.Position, place)).FirstOrDefault()
                    ?? (crossing != null ? Meet(Editor.FindPoints(crossing)[0]) : new Detection<Vector2>(place));
                Manipulator.Point(_pointed);
                return;
            }

            // Here the Junction comes first.
            (_edge, _bend) = (null, null);
            var handle = node == null && IsPicking
                ? FindBend(exact) ?? FindHandle(place, exact, crossing != null) : null;
            var isStraight = KeepsSlope && Manipulator.Align(exact) != null;
            if (handle == null && AwaitsBend && !isStraight)
            {
                // Whatever lies there, the road does not end at it.
                _pointed = new Detection<Vector2>(_pointer);
                Manipulator.Point(_pointed);
                return;
            }
            if (handle == null && isStraight)
            {
                var aligned = RoundFinely(Manipulator.Align(exact).Value);
                _pointed = AwaitsBend ? new Detection<Vector2>(aligned) : FindAhead(aligned);
                _pointer = _pointed.Position;
                Manipulator.Point(_pointed);
                return;
            }

            _pointed = node != null ? new Detection<Vector2>(node.Position, node)
                : handle != null ? new Detection<Vector2>(place)
                : crossing != null && IsDeleting ? Meet(Editor.FindPoints(crossing)[0])
                // To delete a road, the pointer has to be at its Spine, and not where a lane is missing.
                : Avenues.Select(avenue => FindOn(avenue, place)).Where(each => each.HasValue)
                    .Where(each => !IsDeleting || Vector2.Distance(each.Value.Position, place) < SpineReach)
                    .OrderBy(each => Vector2.Distance(each.Value.Position, place)).FirstOrDefault()
                ?? new Detection<Vector2>(place);
            Manipulator.Point(_pointed, handle);

            static Detection<Vector2> Meet(INode<Vector2> point) => new(point.Position, point);
            bool LiesOn(Design design) => design != null && design.Pavement.Any(area => area.Contains(place));
        }

        // Fine enough that a road which goes straight on does not turn.
        private static Vector2 RoundFinely(Vector2 place) => Round(place, 3);

        // What lies at a place straight ahead. The way there keeps its slope, so it comes to a road where both lines
        // cross, and only to a point that lies on it. In a Junction it still goes to the point.
        private Detection<Vector2> FindAhead(Vector2 place)
        {
            const float reach = 1f;
            const float tolerance = 0.05f;
            var start = Bend ?? Start;
            var way = place - start;
            if (way.Length() < tolerance) return new Detection<Vector2>(place);
            way = Vector2.Normalize(way);

            var point = Nodes.Where(node => Vector2.Distance(node.Position, place) <= reach
                && MathF.Abs(Cross(way, node.Position - start)) <= tolerance).FirstOrDefault();
            if (point != null) return new Detection<Vector2>(point.Position, point);
            var found = Avenues.Select(avenue => FindOn(avenue, place)).FirstOrDefault(each => each.HasValue);
            if (found is not { Segment: { } line }) return found ?? new Detection<Vector2>(place);

            // A curve can be crossed more than once.
            var crossings = new List<Vector2>();
            var hinges = ((Segment)line).Hinges;
            for (int i = 1; i < hinges.Count; i++)
            {
                var (from, along) = (hinges[i - 1].Position, hinges[i].Position - hinges[i - 1].Position);
                var slant = Cross(way, along);
                var rate = Cross(way, start - from) / slant;
                if (MathF.Abs(slant) >= 0.001f && rate >= 0f && rate <= 1f) crossings.Add(from + along * rate);
            }

            return crossings.Count == 0 ? found.Value : new Detection<Vector2>(
                RoundFinely(crossings.OrderBy(each => Vector2.Distance(each, place)).First()), segment: line);

            static float Cross(Vector2 one, Vector2 other) => one.X * other.Y - one.Y * other.X;
        }

        // The place that a curved road is pulled to, which can lie far beside it.
        private RoadHandle FindBend(Vector2 exact)
        {
            if (Picked != null || IsDeleting) return null;
            var reach = Math.Max(EdgeReach, BendSize * _scale);
            _bend = Bends.Where(bend => Vector2.Distance(bend.Place, exact) <= reach)
                .OrderBy(bend => Vector2.Distance(bend.Place, exact))
                .Select(bend => ((Avenue, int, Vector2)?)bend).FirstOrDefault();

            return _bend is { } found ? RoadHandle.OfBend(found.Road, found.Index) : null;
        }

        // Null when the place does not lie on the road.
        private Detection<Vector2>? FindOn(Avenue avenue, Vector2 place)
        {
            var line = GetLine(avenue);
            var (along, side) = Measure(line.Hinges, place);
            var (left, right) = GetSides(avenue);
            if (along < 0f || along > line.Length || side < left || side > right) return null;

            // Before the Avenue begins or behind its end lies a Junction.
            var start = Measure(line.Hinges, avenue.Spine.GetPosition((0f, 0f))).Along;
            return along < start ? Meet(line.From)
                : along > start + avenue.Spine.Length ? Meet(line.To)
                : new Detection<Vector2>(
                    line.TryGetPosition(new Location(along), out var on) ? on : place, segment: line);

            // Where the road branches off another one, both meet at the point of that one.
            Detection<Vector2>? Meet(INode<Vector2> end)
            {
                var point = end is Node ? end : Junctions.Select(Editor.FindPoints)
                    .FirstOrDefault(points => points.Contains(end))?[0];
                return point == null ? null : new Detection<Vector2>(point.Position, point);
            }
        }

        private static IEnumerable<Vector2[]> FindGround(Design design) =>
            design == null ? Array.Empty<Vector2[]>() : design.Pavement.Select(FindCorners);

        // Around an area. Its sides follow each other, but each of them can go either way.
        private static Vector2[] FindCorners(Area area)
        {
            var sides = area.Outline.Select(side => side.Hinges.Select(hinge => hinge.Position).ToArray()).ToArray();
            // The second one tells which way the first one goes.
            if (sides.Length > 1 && GetGap(sides[0][0], sides[1]) < GetGap(sides[0][^1], sides[1]))
                Array.Reverse(sides[0]);
            for (int i = 1; i < sides.Length; i++)
            {
                var place = sides[i - 1][^1];
                if (Vector2.Distance(place, sides[i][^1]) < Vector2.Distance(place, sides[i][0]))
                    Array.Reverse(sides[i]);
            }

            return sides.SelectMany(side => side.SkipLast(1)).ToArray();

            static float GetGap(Vector2 place, Vector2[] side) =>
                MathF.Min(Vector2.Distance(place, side[0]), Vector2.Distance(place, side[^1]));
        }

        // From the Spine to the left and the right edge of the pavement of a road that is there.
        public static (float Left, float Right) GetSides(Avenue avenue)
        {
            var lanes = avenue.Lanes.Select(lane => (avenue.Spine.GetPlace(lane.Start).Side, lane.Width)).ToArray();
            return (lanes.Min(lane => lane.Side - lane.Width / 2f) - avenue.Shoulder,
                lanes.Max(lane => lane.Side + lane.Width / 2f) + avenue.Shoulder);
        }

        // Lanes --------------------
        // Null when no lane is meant at the place, and nothing beside the lanes either. As soon as some are picked,
        // only those of the same road are meant. To delete, the outer lanes reach as far as the edges do otherwise.
        private RoadHandle FindHandle(Vector2 place, Vector2 exact, bool isCovered)
        {
            foreach (var free in FreeLanes.OrderBy(each => Vector2.Distance(each.Place, place)).Take(1))
            {
                var isMeant = Picked == null
                    ? MathF.Abs(free.Avenue.Spine.GetPlace(free.Lane.Start).Side) >= SpineReach
                    : Picked.Avenue == free.Avenue;
                if (isMeant && Vector2.Distance(free.Place, place) <= FreeReach)
                    return RoadHandle.OfLane(new LanePick(free.Avenue, free.Along, free.Lane));
            }
            if (isCovered) return null;

            // What lies beside a road can be the pavement of the next one.
            var roads = (Picked != null ? new[] { Picked.Avenue } : Avenues)
                .Select(avenue => (Avenue: avenue, Place: Measure(avenue.Spine.Line.Hinges, exact),
                    Sides: GetSides(avenue)))
                .Where(road => road.Place.Along >= 0f && road.Place.Along <= road.Avenue.Spine.Length).ToArray();
            foreach (var (avenue, (along, side), (left, right)) in roads)
            {
                if (side < left || side > right) continue;
                if (Picked == null && !IsDeleting && FindEdge(avenue, along, side, left, right) is { } edge)
                    return edge;
                return Picked == null && MathF.Abs(side) < SpineReach ? null
                    : FindLane(avenue, along, side) is { } lane ? RoadHandle.OfLane(lane) : null;
            }

            var beside = Picked != null ? null : roads
                .Select(road => FindEdge(
                    road.Avenue, road.Place.Along, road.Place.Side, road.Sides.Left, road.Sides.Right))
                .FirstOrDefault(edge => edge != null);
            if (beside == null || !IsDeleting) return beside;

            var (found, isRight, at) = _edge.Value;
            _edge = null;
            var order = found.Lanes.Where(lane => Reaches(lane, at)).OrderBy(lane => found.Spine.GetPlace(lane.Start).Side).ToArray();
            return RoadHandle.OfLane(new LanePick(found, at, isRight ? order[^1] : order[0]));
        }

        // Along a line, and to the right of it. Before its start and behind its end it would go straight on.
        private static (float Along, float Side) Measure(
            IReadOnlyList<Hinge<Vector2, float>> hinges, Vector2 place)
        {
            var (nearest, found) = (float.PositiveInfinity, (0f, 0f));
            for (int i = 1; i < hinges.Count; i++)
            {
                var (from, to) = (hinges[i - 1], hinges[i]);
                var (way, offset) = (Vector2.Normalize(to.Position - from.Position), place - from.Position);
                var (along, side) = (Vector2.Dot(offset, way), Vector2.Dot(offset, new Vector2(way.Y, -way.X)));
                var on = Math.Clamp(along, 0f, to.Distance - from.Distance);
                var gap = Vector2.Distance(from.Position + way * on, place);
                if (gap >= nearest) continue;

                nearest = gap;
                var isBeyond = i == 1 && along < 0f || i == hinges.Count - 1 && along > on;
                // On the outside of a turn, no leg lies straight beside the place.
                found = isBeyond || on == along ? (from.Distance + along, side)
                    : (from.Distance + on, MathF.CopySign(gap, side));
            }

            return found;
        }

        // Inside of the pavement the edge does not reach far over the shoulder, so that the lane can still be meant.
        private RoadHandle FindEdge(Avenue avenue, float along, float side, float left, float right)
        {
            var isRight = side > (left + right) / 2f;
            var beside = isRight ? side - right : left - side;
            var reach = Math.Max(EdgeReach, EdgeSize * _scale);
            if (beside < -Math.Clamp(avenue.Shoulder / 2f, 0.2f, reach)
                || beside > reach + Math.Max(NewLaneReach, NewLaneSize * _scale)) return null;

            _edge = (avenue, isRight, along);
            return beside <= reach ? RoadHandle.OfShoulder(avenue, isRight) : RoadHandle.OfNewLane(avenue, isRight);
        }

        // The shoulder belongs to the lane beside it, and a gap between two lanes to none.
        private static LanePick FindLane(Avenue avenue, float along, float side)
        {
            var (length, (left, right)) = (avenue.Spine.Length, GetSides(avenue));
            var reach = MathF.Min(side - left, right - side) <= avenue.Shoulder ? avenue.Shoulder + 0.01f : 0.01f;
            var found = avenue.Lanes.FirstOrDefault(lane => Reaches(lane, along) &&
                MathF.Abs(side - avenue.Spine.GetPlace(lane.Start).Side) - lane.Width / 2f <= reach);

            return found == null ? null : new LanePick(
                avenue, along < EndReach ? 0f : along > length - EndReach ? length : along, found);
        }

        // A Junction can have a part of a lane, where nothing of it is left to be picked.
        private static bool Reaches(Lane lane, float along)
        {
            var spine = lane.Avenue.Spine;
            var (start, end) = (spine.GetPlace(lane.Start).Along, spine.GetPlace(lane.End).Along);
            return Math.Min(start, end) <= along && along <= Math.Max(start, end);
        }

        // Tools --------------------
        // Does what the tool is for, where the pointer is.
        public bool Click()
        {
            var (change, handle, marked, names) = (_edge?.Road, Handle, Marked, GetNames(MarkedRoads));
            var click = Manipulator.Click();
            if (click == TdlClick.Refused)
            {
                var start = Picked == null ? "" : FormattableString.Invariant(
                    $"{GetName(Picked.Avenue)}의 {Picked.Along} m에서 차선 {Picked.Lanes.Count}개로 ");
                Refuse(marked is Lane lane ? $"{GetName(lane.Avenue)}의 차선 지우기"
                    : marked is Avenue ? $"{names} 지우기"
                    : handle == TdlHandle.NewLane ? $"{GetName(change)}에 차선 더하기"
                    : FormattableString.Invariant(
                        $"{start}({_pointer.X}, {_pointer.Y}){(AwaitsBend ? "로 휘기" : "")}"));
            }
            else if (click != TdlClick.None) Error = null;

            return click is not (TdlClick.None or TdlClick.Refused);
        }

        private string GetName(Avenue avenue) => Editor.GetName(GetLine(avenue));
        private string GetNames(IEnumerable<Avenue> avenues) => string.Join(", ", avenues.Select(GetName));

        private void Refuse(string what, string reason = null)
        {
            Error = reason ?? Manipulator.Refusal;
            _refusals.Add((Editor.Sentences.Count, $"-- 안 됨: {what}"));
            Edited?.Invoke();
        }

        // Dragging --------------------
        // Takes hold of the point, the road or the edge that the pointer is at. False where there is none.
        public bool Pull(Vector2 place) => Manipulator.Press(place);
        public void PullTo(Vector2 place)
        {
            if (!IsHolding) return;
            Manipulator.Drag(place);
            // The roads come along before there is a text.
            if (IsFollowing || Manipulator.Step is TdlStep.ModifyShoulder or TdlStep.ModifySpine) Refresh();
        }

        // Whether nothing was dragged, so that it was a click.
        public bool EndPull()
        {
            var (change, bent) = (Change, Bending);
            var name = change is { } road ? GetName(road.Road) : bent is { } bending ? GetName(bending.Road)
                : Dragged is { } dragged ? GetNames(dragged.Roads) : null;
            var erased = Area != null ? GetNames(MarkedRoads) : null;
            var result = Manipulator.Release();
            if (result == ManipulatorResult.Dragged) Error = null;
            // Everything is as before again.
            else Refresh();
            if (result == ManipulatorResult.Canceled)
            {
                if (change is { } refused)
                    Refuse(FormattableString.Invariant($"{name}의 갓길 {refused.Template.Shoulder} m"));
                else if (bent is { Bend: var place })
                    Refuse(FormattableString.Invariant($"{name}: ({place.X}, {place.Y})로 휘기"));
                else if (erased != null) Refuse($"{erased} 지우기");
                else if (name != null && Manipulator.Mover.Refusal is { } reason) Refuse($"{name} 옮기기", reason);
            }

            return result == ManipulatorResult.Clicked;
        }

        // Edit --------------------
        public bool EraseSelected()
        {
            var names = string.Join(", ", Selected.Select(GetName).Concat(
                SelectedJunctions.Select(junction => Editor.GetName(Editor.FindPoints(junction)[0]))));
            var click = Manipulator.DropSelected();
            if (click == TdlClick.Refused) Refuse($"{names} 지우기");
            else if (click == TdlClick.Dropped) Error = null;

            return click == TdlClick.Dropped;
        }

        public bool EraseAll()
        {
            Stop();
            return !IsEmpty && Run($"DROP {string.Join(", ", Things.Select(Editor.GetName))}");
        }

        // Lifetime
        public override void Dispose()
        {
            base.Dispose();
            var agency = _space.Agency;
            _space.Dispose();
            agency.Dispose();
        }
    }
}
