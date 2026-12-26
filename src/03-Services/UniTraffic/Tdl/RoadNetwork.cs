using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Sentences;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;

namespace BlackThunder.UniTraffic
{
    // The roads on the lines of a TdlEditor, and the Junctions where they meet. The texts only change the lines, and
    // the roads follow when a text is done: they are drawn, hidden and joined again wherever a line is another one now.
    internal class RoadNetwork
    {
        // Front --------------------
        // In the order in which they were drawn. The halves of a divided one are next to each other.
        public IReadOnlyList<BrushRoad> Roads => _roads;
        public IEnumerable<Junction> Junctions => _junctions.Values.Select(each => each.Junction);

        // A place where a road starts or ends, or would do so.
        public readonly struct Place
        {
            // Null where nothing is yet.
            public readonly INode<Vector2> Point;
            public readonly Vector2 Position;
            // One that goes on there on both sides, and has no point there yet.
            public readonly BrushRoad Road;

            public Place(INode<Vector2> point) : this(point, point.Position, null) { }
            public Place(INode<Vector2> point, Vector2 position, BrushRoad road) =>
                (Point, Position, Road) = (point, position, road);
        }

        // Where a road would branch off another one, and which lanes it would have.
        public readonly struct Fork
        {
            public readonly Place Place;
            // The road that it goes on from, and at which end of it. Of a road that has no point there yet, this is the
            // part before the point for its end, and the one behind it for its start.
            public readonly BrushRoad Source;
            public readonly SpineSide Side;
            // To the right of that road.
            public readonly float Beside;
            public readonly Template Template;
            public Vector2 Start
            {
                get
                {
                    var way = Vector2.Normalize(Source.Line.To.Position - Source.Line.From.Position);
                    return Place.Position + new Vector2(way.Y, -way.X) * Beside;
                }
            }

            public Fork(Place place, BrushRoad source, SpineSide side, float beside, Template template) =>
                (Place, Source, Side, Beside, Template) = (place, source, side, beside, template);
        }

        // What another Update has changed.
        public class Changes
        {
            public IReadOnlyList<Avenue> Erased = Array.Empty<Avenue>();
            public IReadOnlyList<Avenue> Drawn = Array.Empty<Avenue>();
            public IReadOnlyList<Junction> Joined = Array.Empty<Junction>();
        }

        // Raised when a road has ended without a text and others are joined again without it.
        public event Action<Junction> Joined;

        // Control
        // What the editor calls a line or a point.
        public Func<object, string> GetName { get; set; }

        // Internal
        private readonly List<BrushRoad> _roads = new();
        // Those of roads that are there, of dropped ones that can come back, and of a text that is run now.
        private readonly List<RoadLine> _lines = new();
        private readonly Dictionary<INode<Vector2>, (Junction Junction, AvenueEnd[] Ends)> _junctions = new();


        // Content --------------------
        // Lines
        // A new road comes last. The order does not depend on what else the same text does with it.
        public void Add(RoadLine line)
        {
            line.Order = _lines.Select(each => each.Order).DefaultIfEmpty().Max() + 1d;
            _lines.Add(line);
        }

        // The second half of a road stands right behind the first one.
        public void PutBehind(RoadLine source, RoadLine line)
        {
            line.Source = source;
            var next = _lines.Where(each => each != line && each.Order > source.Order).Select(each => each.Order)
                .DefaultIfEmpty(line.Order).Min();
            line.Order = (source.Order + next) / 2d;
        }

        // A road that has got another Template stands where it stood before.
        public void PutInPlace(RoadLine former, RoadLine line) => (line.Former, line.Order) = (former, former.Order);

        // Questions --------------------
        public BrushRoad Find(IReadOnlySegment<Vector2> line) => _roads.Find(road => road.LiesOn(line));
        public BrushRoad FindRoad(Avenue avenue) => _roads.Find(road => road.Avenue == avenue);
        public bool Has(Avenue avenue) => FindRoad(avenue) != null;
        public bool Has(LanePick lanes) => lanes is { Avenue: { IsDisposed: false } avenue } && Has(avenue)
            && lanes.Lanes.All(avenue.Lanes.Contains) && lanes.Along <= avenue.Spine.Length;
        public bool HasRoadAt(INode<Vector2> point) => new BrushPlan(_roads).FindEnds(point).Length > 0;

        // Whether a road can start at a place. One that goes on there is divided for it.
        public bool CanStart(Place place)
        {
            if (!IsFree(place)) return false;
            if (place.Road == null) return true;

            var plan = new BrushPlan(_roads);
            plan.Divide(place.Road, place.Point, place.Position);
            return plan.Fits(new[] { place.Point });
        }

        // Whether a road fits between two places.
        public bool CanLay(Place from, Place to, Template template)
        {
            var end = from.Point == null ? default : new BrushEnd(from.Point);
            return CanLay(from, (end, from.Position), to, template);
        }

        // Whether a road fits that branches off another one.
        public bool CanLay(Fork fork, Place to)
        {
            // Only one point that is not there yet can be null, so that this one is made for the question.
            using var point = fork.Place.Point == null ? new Node(fork.Place.Position) : null;
            var place = new Place(fork.Place.Point ?? point, fork.Place.Position, fork.Place.Road);
            var end = new BrushEnd(place.Point, fork.Source.Line, fork.Side, fork.Beside);
            return CanLay(place, (end, fork.Start), to, fork.Template);
        }

        private bool CanLay(Place from, (BrushEnd End, Vector2 Place) start, Place to, Template template)
        {
            var end = to.Point == null ? default : new BrushEnd(to.Point);
            if (start.End.Point != null && start.End.Point == end.Point
                || from.Road != null && from.Road == to.Road || !IsFree(from) || !IsFree(to)) return false;

            var plan = new BrushPlan(_roads);
            foreach (var place in new[] { from, to })
                if (place.Road != null) plan.Divide(place.Road, place.Point, place.Position);
            plan.Add(start, (end, to.Position), template);

            var points = new[] { start.End.Point, end.Point };
            return plan.Fits(points) && points.All(point => plan.FindJoin(point).LeadsOn);
        }

        // Whether a road that is there can have other lanes and shoulders.
        public bool CanApply(BrushRoad road, Template template)
        {
            var points = FindPoints(road);
            if (!road.IsPlain || !points.All(IsFree)) return false;

            var (before, plan) = (new BrushPlan(_roads), new BrushPlan(_roads));
            plan.Apply(road, template);
            return plan.Fits(points)
                && points.All(point => plan.FindJoin(point).LeadsOn || !before.FindJoin(point).LeadsOn);
        }

        private bool IsFree(Place place) => place.Road is { } road
            ? road.IsPlain && IsFree(road.From.Point) && IsFree(road.To.Point)
            : place.Point == null || IsFree(new BrushEnd(place.Point).Point);

        // Whether another road can go on from a point. Lanes there that were connected without the network are left
        // alone.
        private bool IsFree(INode<Vector2> point)
        {
            var ends = new BrushPlan(_roads).FindEnds(point);
            var junction = _junctions.TryGetValue(point, out var known) ? known.Junction : null;
            return ends.SelectMany(end => end.Stroke.GetArm(end.Side).Tracks)
                .SelectMany(track => Lane.FindAt(track.Node)).All(lane => lane.Avenue == null
                    ? lane.Junction == junction
                    : ends.Any(end => end.Stroke.Road.Avenue == lane.Avenue));
        }

        // Where the Avenue of a road ends at a point, before the Junction that is there. It is found from the lines
        // alone, so that a text does not have to be done before the next sentence can ask for it.
        public Vector2 FindEnd(RoadLine line, INode<Vector2> point)
        {
            var side = line.From == point ? SpineSide.Start : SpineSide.End;
            var way = line.To.Position - line.From.Position;
            var cut = new BrushPlan(_lines.Where(each => each.IsPresent).ToArray()).FindCut(line, side);
            return point.Position + Vector2.Normalize(side == SpineSide.Start ? way : -way) * cut;
        }

        // The point where a Junction lies, and those beside it at which roads branch off.
        public INode<Vector2>[] FindPoints(Junction junction)
        {
            var point = _junctions.FirstOrDefault(each => each.Value.Junction == junction).Key;
            return point == null ? Array.Empty<INode<Vector2>>() : _roads
                .SelectMany(road => new[] { road.From, road.To }).Where(end => end.Point == point && end.IsBranch)
                .Select(end => end.Node).Prepend(point).ToArray();
        }

        // Where a road goes on from some lanes of another one toward a place. It goes on with them as if it were that
        // road, which can also be the one that comes from the other side. Null where nothing can branch off.
        public Fork? FindFork(LanePick pick, Vector2 place)
        {
            var road = FindRoad(pick.Avenue);
            if (road == null) return null;
            var line = road.Line;
            var way = Vector2.Normalize(line.To.Position - line.From.Position);
            var toward = Vector2.Dot(place - pick.Position, way);

            if (pick.Side is not { } side)
            {
                var along = MathF.Round(road.GetCut(SpineSide.Start) + pick.Along, 3);
                return Create(new Place(null, line.From.Position + way * along, road), road,
                    toward >= 0f ? SpineSide.End : SpineSide.Start, pick.Lanes);
            }

            var end = side == SpineSide.Start ? road.From : road.To;
            // A road that has just branched off itself.
            if (end.IsBranch) return null;
            var isAhead = side == SpineSide.End ? toward >= 0f : toward < 0f;
            if (!isAhead)
            {
                var ends = new BrushPlan(_roads).FindEnds(end.Point);
                var own = ends.First(each => each.Stroke.Road == road && each.Side == side);
                var others = ends.Where(each => (each.Stroke.Road != road || each.Side != side)
                    && !each.Stroke.GetEnd(each.Side).IsBranch).ToArray();
                if (others.Length == 1)
                {
                    var (stroke, otherSide) = others[0];
                    var lanes = stroke.GetArm(otherSide).FindPairs(own.Stroke.GetArm(side))
                        .Where(pair => pick.Lanes.Contains(pair.Other.Lane)).Select(pair => pair.Own.Lane).ToArray();
                    if (lanes.Length == pick.Lanes.Count)
                        return Create(new Place(end.Point), stroke.Road, otherSide, lanes);
                }
            }

            return Create(new Place(end.Point), road, side, pick.Lanes);
        }

        // Seen from the start of a road, the lanes lie the other way around than seen from its end.
        private static Fork Create(Place place, BrushRoad source, SpineSide side, IReadOnlyList<Lane> lanes)
        {
            var avenue = source.Avenue;
            var sides = lanes.Select(lane =>
            {
                var way = avenue.GetWay(lane);
                return (side == SpineSide.Start ? way.From : way.To).Side;
            }).ToArray();
            var middle = (lanes.Zip(sides, (lane, at) => at - lane.Width / 2f).Min()
                + lanes.Zip(sides, (lane, at) => at + lane.Width / 2f).Max()) / 2f;

            return new Fork(place, source, side, middle, CreateTemplate(avenue, side, lanes, middle));
        }

        // Of a road that goes on with some lanes of another one behind an end of it. Its Spine lies in the middle.
        private static Template CreateTemplate(
            Avenue avenue, SpineSide side, IEnumerable<Lane> lanes, float middle)
        {
            var isReversed = side == SpineSide.Start;
            return new Template(avenue.Shoulder, lanes.Select(lane =>
            {
                var way = avenue.GetWay(lane);
                var at = (isReversed ? way.From : way.To).Side - middle;
                return new LaneData(isReversed ? -at : at,
                    avenue.GetDirection(lane) == LaneDirection.Forward != isReversed
                        ? LaneDirection.Forward : LaneDirection.Backward, lane.Width);
            }).OrderBy(lane => lane.DeltaPosition).ToArray());
        }

        // Of a road that goes on from a point toward a place as if it were the one that is there already. Of several,
        // that is the one which leads there most nearly straight on. Null where no road is.
        public Template FindTemplate(INode<Vector2> point, Vector2 place)
        {
            var way = place - point.Position;
            if (way != default) way = Vector2.Normalize(way);
            // Between both halves of a road that is crossed at a right angle, the first one counts.
            var (stroke, side) = new BrushPlan(_roads).FindEnds(point)
                .Where(end => !end.Stroke.GetEnd(end.Side).IsBranch && end.Stroke.GetArm(end.Side).Tracks.Count > 0)
                .OrderBy(end => MathF.Round(
                    Vector2.Dot(way, Vector2.Normalize(end.Stroke.GetArm(end.Side).Way)), 3)).FirstOrDefault();
            if (stroke.Road is not { } road) return null;
            if (side == SpineSide.End && road.IsPlain) return road.Line.GetTemplate();

            var avenue = road.Avenue;
            return CreateTemplate(
                avenue, side, LanePick.FindLanes(avenue, avenue.GetEnd(side).Along), middle: 0f);
        }

        // The directions in which a road would go straight on from a point, where no other road lies already.
        public IEnumerable<Vector2> FindWaysOn(INode<Vector2> point)
        {
            var ways = new BrushPlan(_roads).FindEnds(point)
                .Select(end => Vector2.Normalize(end.Stroke.GetArm(end.Side).Way)).ToArray();
            return ways.Select(way => -way).Where(way => !ways.Any(other => BrushJoin.IsNarrow(way, other)));
        }

        // The other ends of the roads at a point.
        public IEnumerable<Vector2> FindNeighbors(INode<Vector2> point) => new BrushPlan(_roads).FindEnds(point)
            .Where(end => !end.Stroke.GetEnd(end.Side).IsBranch)
            .Select(end => end.Side == SpineSide.Start ? end.Stroke.ToPlace : end.Stroke.FromPlace);

        // Says why there cannot be roads on the lines as a text has left them, or null. The roads themselves are still
        // as they were before it.
        public string FindFault(IReadOnlyCollection<object> touched)
        {
            var lines = _lines.Where(line => line.IsPresent).ToArray();
            var added = lines.Where(line => !_roads.Contains(line.Road)).ToArray();
            foreach (var line in lines)
            {
                var (from, to) = (new BrushEnd(line.From), new BrushEnd(line.To));
                foreach (var end in new[] { from, to })
                {
                    if (end.Node is LanePoint beside && !end.IsBranch) return
                        $"{GetName(line)} branches off {GetName(beside.Line)}, which goes on at {GetName(beside)}. It "
                        + $"can only do so at an end of it, so SPLIT {GetName(beside.Line)} there first.";
                    if (end.IsBranch && end.Point is LanePoint) return
                        $"{GetName(end.Source)} has only just branched off itself at {GetName(end.Point)}, so "
                        + $"{GetName(line)} cannot do so there.";
                }

                if (from.Point == to.Point) return $"{GetName(line)} would end where it starts.";
            }

            foreach (var line in added)
            {
                foreach (var point in new[] { line.From, line.To })
                    if (point is not LanePoint && (point as ISegmentPin)?.AnchorSegment is RoadLine other) return
                        $"{GetName(point)} is only attached to {GetName(other)}. The roads meet there after "
                        + $"SPLIT {GetName(other)} AT {GetName(point)}.";

                if (FindOrigin(line) is { Road: { IsPlain: false } } origin) return line.Former != null
                    ? $"The lanes of {GetName(line)} do not all go through, so it cannot get others."
                    : $"The lanes of {GetName(origin)} do not all go through, so it cannot be split.";
                var points = line.Source?.Road is { } divided
                    ? new[] { divided.From.Point, divided.To.Point } : FindPoints(line);
                foreach (var point in points)
                    if (!IsFree(point)) return $"Other lanes are connected at {GetName(point)}.";
            }

            // Where the roads are not like before. The rest was good enough already.
            var changed = new HashSet<INode<Vector2>>();
            foreach (var line in lines)
            {
                var (from, to) = (new BrushEnd(line.From), new BrushEnd(line.To));
                if (added.Contains(line))
                {
                    changed.Add(from.Point);
                    if (line.Source == null) changed.Add(to.Point);
                    continue;
                }

                if (!from.IsSame(line.Road.From)) changed.Add(from.Point);
                if (!to.IsSame(line.Road.To)) changed.Add(to.Point);
                if (new[] { line.From, line.To }.Any(point =>
                    line.Road.HasMoved(point) && (point is ISegmentPin || touched.Contains(point))))
                {
                    changed.Add(from.Point);
                    changed.Add(to.Point);
                }
            }

            var plan = new BrushPlan(lines);
            if (plan.FindFault(changed) is { } fault)
            {
                if (fault.Road is { } road)
                    return $"{GetName(road.Line)} is {Write(road.Way.Length())} long, but needs {Write(fault.Needed)} "
                        + "with its corners.";
                return fault.Kind switch
                {
                    BrushFault.Unmatched => $"A road that branches off at {GetName(fault.Point)} has other lanes than "
                        + "the ones that it goes on from.",
                    BrushFault.Crossing => $"A road branches off across other lanes at {GetName(fault.Point)}. It has "
                        + "to go on from the outermost ones on its side.",
                    BrushFault.Crowded => $"More than two roads meet at {GetName(fault.Point)}, so none can branch off "
                        + "there.",
                    _ => $"Two roads are less than 30 degrees from each other at {GetName(fault.Point)}, or less than "
                        + "15 where one branches off.",
                };
            }

            var before = new BrushPlan(_roads);
            foreach (var line in added.Where(line => line.Source == null))
            {
                foreach (var point in FindPoints(line))
                {
                    var wasAlone = line.Former != null && before.FindJoin(point) is { LeadsOn: false };
                    if (!wasAlone && !plan.FindJoin(point).LeadsOn)
                        return $"No vehicle can go on between {GetName(line)} and the others at {GetName(point)}.";
                }
            }

            return null;

            // The road that a line comes from which has none yet, also when several sentences lie between them.
            static RoadLine FindOrigin(RoadLine line)
            {
                do line = line.Former ?? line.Source;
                while (line is { Road: null });
                return line;
            }

            static INode<Vector2>[] FindPoints(RoadLine line) =>
                new[] { new BrushEnd(line.From).Point, new BrushEnd(line.To).Point };

            string Write(float length) => SentenceNumber.Write(MathF.Round(length, 2));
        }

        // Updates --------------------
        // Takes over what the lines are now.
        public Changes Update()
        {
            _lines.RemoveAll(line => line.IsDisposed);
            var present = _lines.Where(line => line.IsPresent).ToArray();
            var gone = _roads.Where(road => !present.Contains(road.Line)).ToArray();
            var changed = _roads.Except(gone).Where(road => road.HasChanged).ToArray();
            var added = present.Where(line => !_roads.Contains(line.Road)).ToArray();
            if (gone.Length + changed.Length + added.Length == 0) return new Changes();

            // Where a road does not end any more, nothing of it is left before anything new comes.
            var points = gone.Concat(changed).SelectMany(FindPoints).ToList();
            var left = gone.SelectMany(FindPoints).Concat(changed.SelectMany(road => new[]
            {
                road.From.IsSame(new BrushEnd(road.Line.From)) ? null : road.From.Point,
                road.To.IsSame(new BrushEnd(road.Line.To)) ? null : road.To.Point,
            })).Where(point => point != null).Distinct().ToArray();
            foreach (var point in left)
            {
                Release(point);
                Separate(point);
            }

            foreach (var road in gone) _roads.Remove(road);
            foreach (var road in changed) road.Follow();
            foreach (var line in added) Draw(line);
            points.AddRange(changed.Concat(added.Select(line => line.Road)).SelectMany(FindPoints));

            return new Changes
            {
                Erased = gone.Select(road => road.Avenue).ToArray(),
                Drawn = _roads.Where(road => added.Contains(road.Line)).Select(road => road.Avenue).ToArray(),
                Joined = Settle(points.Distinct().ToArray()),
            };
        }

        private static INode<Vector2>[] FindPoints(BrushRoad road) => new[] { road.From.Point, road.To.Point };

        // A road that comes back is the same one as before, and also stands where it was.
        private void Draw(RoadLine line)
        {
            if (line.Road == null)
            {
                var road = new BrushRoad(line);
                (line.Road, line.Former) = (road, null);
                road.Avenue.Ended += () => Forget(road);
            }
            else line.Road.Follow();

            var index = _roads.FindIndex(road => road.Line.Order > line.Order);
            _roads.Insert(index < 0 ? _roads.Count : index, line.Road);
        }

        // The Avenue has ended.
        private void Forget(BrushRoad road)
        {
            var wasThere = _roads.Remove(road);
            road.Dispose();
            if (!wasThere) return;
            // Roads that have branched off it go on alone.
            var branches = _roads.SelectMany(each => new[] { each.From, each.To })
                .Where(end => end.Source == road.Line).Select(end => end.Node);
            foreach (var junction in Settle(FindPoints(road).Concat(branches).ToArray())) Joined?.Invoke(junction);
        }

        // Without a text. Nothing moves when a road would get too short or come too near to the next one.
        public bool TryMove(Node point, Vector2 position, out Junction[] joined)
        {
            joined = Array.Empty<Junction>();
            if (!HasRoadAt(point)) throw new ArgumentException("No road ends there.", nameof(point));
            var plan = new BrushPlan(_roads, point, position);
            var points = FindPoints(plan, point);
            if (!plan.Fits(points)) return false;

            joined = Move(plan, points, point, position);
            return true;
        }

        // To where a point was before. The roads lay there already, so that nobody asks whether they fit.
        public Junction[] PutBack(Node point, Vector2 position)
        {
            var plan = new BrushPlan(_roads, point, position);
            return Move(plan, FindPoints(plan, point), point, position);
        }

        // Roads that branch off move along, and their other ends see them from another side.
        private static INode<Vector2>[] FindPoints(BrushPlan plan, INode<Vector2> moved) => plan.FindEnds(moved)
            .SelectMany(end => new[] { end.Stroke.From.Point, end.Stroke.To.Point })
            .Concat(plan.FindMoved()).Distinct().ToArray();

        private Junction[] Move(BrushPlan plan, INode<Vector2>[] points, Node point, Vector2 position)
        {
            // All roads are long enough on the way there, too.
            Shorten(plan, points);
            point.Position = position;
            foreach (var road in _roads.Where(road => road.HasChanged)) road.Follow();
            return Settle(points);
        }

        // Points --------------------
        // Joins the roads at some points as they lie now. Returns the Junctions that were not there before.
        private Junction[] Settle(IReadOnlyCollection<INode<Vector2>> points)
        {
            Shorten(new BrushPlan(_roads), points);
            return points.Select(Settle).Where(junction => junction != null).ToArray();
        }

        // No road leaves out more than it will, so that all of them have a shape while they are joined.
        private static void Shorten(BrushPlan plan, IEnumerable<INode<Vector2>> points)
        {
            foreach (var point in points)
            {
                if (plan.FindJoin(point) is not { } join) continue;
                foreach (var ((stroke, side), cut) in plan.FindEnds(point).Zip(join.Cuts, (end, cut) => (end, cut)))
                    stroke.Road.SetCut(side, Math.Min(stroke.Road.GetCut(side), cut));
            }
        }

        private Junction Settle(INode<Vector2> point)
        {
            var plan = new BrushPlan(_roads);
            // Someone else can have moved them.
            if (plan.FindJoin(point) is not { } join) return null;

            var ends = plan.FindEnds(point);
            var avenues = ends.Select(end => end.Stroke.Road.Avenue.GetEnd(end.Side)).ToArray();
            if (_junctions.TryGetValue(point, out var known) && !(join.HasJunction && !known.Junction.IsDisposed
                && known.Ends.SequenceEqual(avenues))) Release(point);
            if (join.HasJunction) Separate(point);
            foreach (var ((stroke, side), cut) in ends.Zip(join.Cuts, (end, cut) => (end, cut)))
            {
                // Only where a road was taken away the others can be too short.
                var other = stroke.Road.GetCut(side == SpineSide.Start ? SpineSide.End : SpineSide.Start);
                var room = stroke.Way.Length() - other - BrushPlan.MinLength;
                stroke.Road.SetCut(side, Math.Min(cut, Math.Max(room, 0f)));
            }

            if (!join.HasJunction)
            {
                if (ends.Length == 2) Connect(ends[0], ends[1]);
                return null;
            }
            if (_junctions.ContainsKey(point))
            {
                if (ends.Length > 2 && known.Junction.Branches.Count == 0) known.Junction.ReconnectLanes(avenues);
                return null;
            }

            // A road that only bends has no other one that crosses it, and none that branches off does so.
            var junction = new Junction();
            var sources = BrushPlan.FindSources(ends);
            var roads = avenues.Where((_, i) => sources[i] < 0).ToArray();
            if (roads.Length == 2) junction.Through = (roads[0], roads[1]);
            junction.ConnectLanes(roads);
            junction.Branches = avenues.Where((_, i) => sources[i] >= 0).ToArray();
            for (int i = 0; i < ends.Length; i++)
                if (sources[i] >= 0) Branch(junction, ends[i], ends[sources[i]]);
            if (junction.Lanes.Count == 0)
            {
                junction.Dispose();
                return null;
            }

            _junctions.Add(point, (junction, avenues));
            return junction;
        }

        private static void Branch(
            Junction junction,
            (BrushPlan.Stroke Stroke, SpineSide Side) branch,
            (BrushPlan.Stroke Stroke, SpineSide Side) source)
        {
            foreach (var (own, other) in branch.Stroke.GetArm(branch.Side).FindPairs(source.Stroke.GetArm(source.Side)))
                if (own.IsLeaving) junction.AddLane(other.Lane, own.Lane);
                else junction.AddLane(own.Lane, other.Lane);
        }

        private void Release(INode<Vector2> point)
        {
            if (_junctions.Remove(point, out var known)) known.Junction.Dispose();
        }

        // The later road goes on from the Nodes of the one before it.
        private static void Connect(
            (BrushPlan.Stroke Stroke, SpineSide Side) one, (BrushPlan.Stroke Stroke, SpineSide Side) other)
        {
            foreach (var (own, next) in one.Stroke.GetArm(one.Side).FindPairs(other.Stroke.GetArm(other.Side)))
                if (own.Node != next.Node) other.Stroke.Road.Avenue.Exchange(next.Node, own.Node);
        }

        // Each road at a point has Nodes of its own.
        private void Separate(INode<Vector2> point)
        {
            foreach (var (stroke, side) in new BrushPlan(_roads).FindEnds(point))
            {
                var (road, spine) = (stroke.Road.Avenue, stroke.Road.Avenue.Spine);
                foreach (var track in stroke.GetArm(side).Tracks)
                    if (!spine.Owns(track.Node)) road.Exchange(track.Node, spine.AddNode(spine.GetPlace(track.Node)));
            }
        }
    }
}
