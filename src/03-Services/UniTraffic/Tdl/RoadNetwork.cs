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
            // How far along that road it comes to the lanes between both of its ends. Null at an end.
            public readonly float? Along;
            public Vector2 Start
            {
                get
                {
                    var shape = Source.Line.Shape;
                    var way = Place.Road != null ? shape.GetDirection(Source.Measure(Place.Position))
                        : Vector2.Normalize(shape.GetWay(Side));
                    return Place.Position + new Vector2(way.Y, -way.X) * Beside;
                }
            }

            public Fork(
                Place place, BrushRoad source, SpineSide side, float beside, Template template, float? along = null) =>
                (Place, Source, Side, Beside, Template, Along) = (place, source, side, beside, template, along);

            // With a point for the place where there is none yet.
            public (Place From, BrushEnd End) GetStart(INode<Vector2> point) => Along is { } along
                ? (new Place(point, Start, null), new BrushEnd(point, Source.Line, along, Beside))
                : (new Place(Place.Point ?? point, Place.Position, Place.Road),
                    new BrushEnd(Place.Point ?? point, Source.Line, Side, Beside));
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
        // How far behind a place still lies beside it.
        private const float AcrossTolerance = 0.01f;
        private readonly List<BrushRoad> _roads = new();
        // Those of roads that are there, of dropped ones that can come back, and of a text that is run now.
        private readonly List<RoadLine> _lines = new();
        private readonly Dictionary<INode<Vector2>, Meeting> _junctions = new();

        // A Junction and what it was made from. When anything of it is different, there is another one.
        private class Meeting
        {
            public Junction Junction;
            public AvenueEnd[] Ends;
            public (Lane From, Lane To)[] Outer = Array.Empty<(Lane, Lane)>();
            // Where the roads come to some lanes of another one, and how they do.
            public Opening Opening;
            public (int Road, float Own, float Other)[] Links;
        }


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

        // In the order of the roads, because the later one of two gives way.
        private RoadLine[] FindPresent() => _lines.Where(line => line.IsPresent).OrderBy(line => line.Order).ToArray();

        // Questions --------------------
        public BrushRoad Find(IReadOnlySegment<Vector2> line) => _roads.Find(road => road.LiesOn(line));
        public BrushRoad FindRoad(Avenue avenue) => _roads.Find(road => road.Avenue == avenue);
        public bool Has(Avenue avenue) => FindRoad(avenue) != null;
        // A road that has got shorter or longer can have its end so near to the place that no point fits between them.
        public bool Has(LanePick lanes) => lanes is { Avenue: { IsDisposed: false } avenue, Along: var along }
            && Has(avenue) && lanes.Lanes.All(avenue.Lanes.Contains)
            && (along == 0f || along == avenue.Spine.Length
                || along >= Spine.MinGap && along <= avenue.Spine.Length - Spine.MinGap);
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

        // Whether a road fits between two places. With a bend it is a curve that is pulled there.
        public bool CanLay(Place from, Place to, Template template, Vector2? bend = null)
        {
            var end = from.Point == null ? default : new BrushEnd(from.Point);
            return CanLay(from, (end, from.Position), to, template, bend);
        }

        // Whether a road fits that branches off another one.
        public bool CanLay(Fork fork, Place to, Vector2? bend = null)
        {
            // Only one point that is not there yet can be null, so that this one is made for the question.
            using var point = fork.Place.Point == null ? new Node(fork.Place.Position) : null;
            if (fork.Along != null && !fork.Source.IsPlain || to.Road == fork.Source && to.Road != null) return false;
            var (place, end) = fork.GetStart(point);
            return CanLay(place, (end, fork.Start), to, fork.Template, bend);
        }

        private bool CanLay(
            Place from, (BrushEnd End, Vector2 Place) start, Place to, Template template, Vector2? bend)
        {
            var end = to.Point == null ? default : new BrushEnd(to.Point);
            if (start.End.Point != null && start.End.Point == end.Point
                || from.Road != null && from.Road == to.Road || !IsFree(from) || !IsFree(to)) return false;

            var plan = new BrushPlan(_roads);
            foreach (var place in new[] { from, to })
                if (place.Road != null) plan.Divide(place.Road, place.Point, place.Position);
            plan.Add(start.End, end, new RoadShape(start.Place, to.Position, bend), template);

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

        // Whether a curve from a place can go toward another one, wherever it ends.
        public bool CanHead(Place from, Vector2 bend, Template template) =>
            CanHead(from, (new BrushEnd(from.Point), from.Position), bend, template);

        public bool CanHead(Fork fork, Vector2 bend)
        {
            using var point = fork.Place.Point == null ? new Node(fork.Place.Position) : null;
            if (fork.Along != null && !fork.Source.IsPlain) return false;
            var (place, end) = fork.GetStart(point);
            return CanHead(place, (end, fork.Start), bend, fork.Template);
        }

        private bool CanHead(Place from, (BrushEnd End, Vector2 Place) start, Vector2 bend, Template template)
        {
            if (!IsFree(from) || Vector2.Distance(start.Place, bend) < BrushPlan.MinLength) return false;

            var plan = new BrushPlan(_roads);
            if (from.Road != null) plan.Divide(from.Road, from.Point, from.Position);
            plan.Add(start.End, default, new RoadShape(start.Place, bend), template);
            // How long it gets is not known yet.
            return plan.FindFault(new[] { start.End.Point })?.Kind
                    is null or BrushFault.Short or BrushFault.Tight or BrushFault.NoRoom
                && plan.FindJoin(start.End.Point).LeadsOn;
        }

        // Whether a road that is there can be another curve. Its ends stay.
        public bool CanBend(BrushRoad road, RoadShape shape)
        {
            var points = FindPoints(road);
            if (!points.All(IsFree)) return false;

            var plan = new BrushPlan(_roads, bent: (road, shape));
            return plan.Fits(points.Concat(plan.FindMoved()).Distinct().ToArray());
        }

        private bool IsFree(Place place) => place.Road is { } road
            ? road.IsPlain && IsFree(road.From.Point) && IsFree(road.To.Point)
            : place.Point == null || IsFree(new BrushEnd(place.Point).Point);

        // Whether another road can go on from a point. Lanes there that were connected without the network are left
        // alone.
        private bool IsFree(INode<Vector2> point)
        {
            if (new BrushEnd(point) is { IsBeside: true, Source: { Road: { IsPlain: false } } }) return false;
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
            var (shape, cut) = (
                line.Shape, new BrushPlan(FindPresent()).FindCut(line, side));
            if (!shape.IsStraight) return shape.GetPosition(side == SpineSide.Start ? cut : shape.Length - cut);
            var way = shape.GetWay(side);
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
            var shape = road.Line.Shape;
            var along = MathF.Round(road.GetCut(SpineSide.Start) + pick.Along, 3);
            // A way straight across is one ahead.
            var toward = Vector2.Dot(place - pick.Position, shape.GetDirection(along)) + AcrossTolerance;

            if (pick.Side is not { } side)
                return Create(new Place(null, shape.GetPosition(along), road), road,
                    toward >= 0f ? SpineSide.End : SpineSide.Start, pick.Lanes, along);

            var end = side == SpineSide.Start ? road.From : road.To;
            // A road that has just branched off itself.
            if (end.Source != null) return null;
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
        private static Fork Create(
            Place place, BrushRoad source, SpineSide side, IReadOnlyList<Lane> lanes, float? along = null)
        {
            var avenue = source.Avenue;
            var sides = lanes.Select(lane =>
            {
                var way = avenue.GetWay(lane);
                return (side == SpineSide.Start ? way.From : way.To).Side;
            }).ToArray();
            var middle = (lanes.Zip(sides, (lane, at) => at - lane.Width / 2f).Min()
                + lanes.Zip(sides, (lane, at) => at + lane.Width / 2f).Max()) / 2f;

            return new Fork(place, source, side, middle, CreateTemplate(avenue, side, lanes, middle), along);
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

        // The directions in which roads lead away from a point. One of them can be left out.
        public Vector2[] FindWays(INode<Vector2> point, BrushRoad except = null) => new BrushPlan(_roads)
            .FindEnds(point).Where(end => end.Stroke.Road != except)
            .Select(end => Vector2.Normalize(end.Stroke.GetArm(end.Side).Way)).ToArray();

        // The same for lanes, which can lie in the middle of a road that leads away on both sides there.
        public Vector2[] FindWaysAt(LanePick pick)
        {
            if (FindRoad(pick.Avenue) is not { } road) return Array.Empty<Vector2>();
            if (pick.Side is { } side) return FindWays(side == SpineSide.Start ? road.From.Point : road.To.Point);

            var way = road.Line.Shape.GetDirection(road.GetCut(SpineSide.Start) + pick.Along);
            return new[] { way, -way };
        }

        // The roads that end at a point and do not branch off there.
        public (BrushRoad Road, SpineSide Side)[] FindRoads(INode<Vector2> point) => new BrushPlan(_roads)
            .FindEnds(point).Where(end => !end.Stroke.GetEnd(end.Side).IsBranch)
            .Select(end => (end.Stroke.Road, end.Side)).ToArray();

        // Says why there cannot be roads on the lines as a text has left them, or null. The roads themselves are still
        // as they were before it.
        public string FindFault(IReadOnlyCollection<object> touched)
        {
            var lines = FindPresent();
            var added = lines.Where(line => !_roads.Contains(line.Road)).ToArray();
            foreach (var line in lines)
            {
                var (from, to) = (new BrushEnd(line.From), new BrushEnd(line.To));
                foreach (var end in new[] { from, to })
                {
                    if (end.IsBeside && end.Source.Road is { IsPlain: false }) return
                        $"The lanes of {GetName(end.Source)} do not all go through, so {GetName(line)} cannot come to "
                        + "them.";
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
                var isBent = line.Road.HasBent
                    && (touched.Contains(line) || line.ShaperEntry?.Handles.Any(touched.Contains) == true);
                if (isBent || new[] { line.From, line.To }.Any(point =>
                        line.Road.HasMoved(point) && (point is ISegmentPin || touched.Contains(point))))
                {
                    changed.Add(from.Point);
                    changed.Add(to.Point);
                }
            }

            var plan = new BrushPlan(lines);
            if (plan.FindFault(changed) is { } fault)
            {
                return fault.Kind switch
                {
                    BrushFault.Short => $"{GetName(fault.Road.Value.Line)} is {Write(fault.Found)} long, but needs "
                        + $"{Write(fault.Needed)} with its corners.",
                    BrushFault.Tight => $"{GetName(fault.Road.Value.Line)} turns with a radius of "
                        + $"{Write(fault.Found)}, but its lanes need {Write(fault.Needed)}.",
                    BrushFault.Unmatched => $"A road that branches off at {GetName(fault.Point)} has other lanes than "
                        + "the ones that it goes on from.",
                    BrushFault.Crossing => $"A road branches off across other lanes at {GetName(fault.Point)}. All "
                        + "lanes between it and its side have to go the same way.",
                    BrushFault.Crowded => $"More than two roads meet at {GetName(fault.Point)}, so none can branch off "
                        + "there.",
                    BrushFault.Double => $"{GetName(fault.Road.Value.Line)} would lie on another road all the way.",
                    _ => $"There is no room at {GetName(fault.Point)} for a road to come to the lanes there. It lies too "
                        + "near to an end of the other road, or to another one that does so.",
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
            var present = FindPresent();
            var gone = _roads.Where(road => !present.Contains(road.Line)).ToArray();
            var changed = _roads.Except(gone).Where(road => road.HasChanged).ToArray();
            var added = present.Where(line => !_roads.Contains(line.Road)).ToArray();
            if (gone.Length + changed.Length + added.Length == 0) return new Changes();

            // Where a road does not end any more, nothing of it is left before anything new comes.
            var points = gone.Concat(changed).SelectMany(FindPoints).ToList();
            var beside = _junctions.Where(each => gone.Any(road => road.Avenue == each.Value.Opening?.Avenue))
                .Select(each => each.Key).ToArray();
            points.AddRange(beside);
            var left = gone.SelectMany(FindPoints).Concat(beside).Concat(changed.SelectMany(road => new[]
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
                .Where(end => end.Source == road.Line).Select(end => end.Node).Distinct();
            foreach (var junction in Settle(FindPoints(road).Concat(branches).ToArray())) Joined?.Invoke(junction);
        }

        // Moves points and handles without a text. Nothing moves when a road would get too short or come too near to
        // the next one.
        public bool TryMove(IReadOnlyDictionary<object, Vector2> places, out Junction[] joined)
        {
            joined = Array.Empty<Junction>();
            var plan = new BrushPlan(_roads, places);
            var points = FindPoints(plan, places);
            if (!plan.Fits(points)) return false;

            joined = Move(plan, points, places);
            return true;
        }

        // To where all of it was before. The roads lay there already, so that nobody asks whether they fit.
        public Junction[] PutBack(IReadOnlyDictionary<object, Vector2> places)
        {
            var plan = new BrushPlan(_roads, places);
            return Move(plan, FindPoints(plan, places), places);
        }

        // Roads that branch off move along, and their other ends see them from another side.
        private static INode<Vector2>[] FindPoints(BrushPlan plan, IReadOnlyDictionary<object, Vector2> places) =>
            places.Keys.OfType<INode<Vector2>>().SelectMany(plan.FindEnds)
                .SelectMany(end => new[] { end.Stroke.From.Point, end.Stroke.To.Point })
                .Concat(plan.FindMoved()).Distinct().ToArray();

        private Junction[] Move(
            BrushPlan plan, INode<Vector2>[] points, IReadOnlyDictionary<object, Vector2> places)
        {
            // All roads are long enough on the way there, too.
            Shorten(plan, points);
            foreach (var (thing, place) in places)
                if (thing is Node node) node.Position = place;
                else ((ControlHandle<Vector2>)thing).Position = place;
            foreach (var road in _roads.Where(road => road.HasChanged)) road.Follow();
            return Settle(points);
        }

        // Gives a road another curve without a text. It has to fit, unless it is the one from before.
        public Junction[] Bend(BrushRoad road, RoadShape shape, ShaperEntry<Vector2> entry)
        {
            var plan = new BrushPlan(_roads, bent: (road, shape));
            var points = FindPoints(road).Concat(plan.FindMoved()).Distinct().ToArray();
            Shorten(plan, points);
            road.Line.ShaperEntry = entry;
            foreach (var each in _roads.Where(each => each.HasChanged)) each.Follow();
            return Settle(points);
        }

        // The same for its shoulders.
        public Junction[] Widen(BrushRoad road, float shoulder)
        {
            road.Avenue.Shoulder = shoulder;
            return Settle(FindPoints(road));
        }

        // Points --------------------
        // Joins the roads at some points as they lie now. Returns the Junctions that were not there before.
        private Junction[] Settle(IReadOnlyCollection<INode<Vector2>> points)
        {
            var plan = new BrushPlan(_roads);
            points = FindBeside(plan, points);
            Shorten(plan, points);
            return points.Select(Settle).Where(junction => junction != null).ToArray();
        }

        // Together with all points at which others come to a road that lies differently now, behind those of that road.
        private INode<Vector2>[] FindBeside(BrushPlan plan, IEnumerable<INode<Vector2>> points)
        {
            var all = points.Where(point => plan.FindHost(plan.FindEnds(point)) == null).ToList();
            var others = points.Except(all).ToArray();
            for (int i = 0; i < all.Count; i++) Add(all[i]);
            foreach (var point in others)
                if (!all.Contains(point)) all.Add(point);
            for (int i = 0; i < all.Count; i++) Add(all[i]);
            var order = new List<INode<Vector2>>();
            foreach (var point in all) Put(point);
            return order.ToArray();

            // Where a road starts has to be known before others come to it.
            void Put(INode<Vector2> point)
            {
                if (order.Contains(point) || !all.Contains(point)) return;
                if (plan.FindHost(plan.FindEnds(point)) is { Stroke: var host })
                    foreach (var end in new[] { host.From.Point, host.To.Point }) Put(end);
                if (!order.Contains(point)) order.Add(point);
            }

            void Add(INode<Vector2> point) => all.AddRange(plan.FindEnds(point)
                .SelectMany(end => plan.FindBeside(end.Stroke.Line)).Except(all).ToArray());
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
            if (join.Beside != null) return Settle(point, ends, join, plan.FindHost(ends).Value.Stroke.Road);
            var avenues = ends.Select(end => end.Stroke.Road.Avenue.GetEnd(end.Side)).ToArray();
            ends = ends.Where((_, i) => join.AreIn[i]).ToArray();
            avenues = avenues.Where((_, i) => join.AreIn[i]).ToArray();
            var sources = BrushPlan.FindSources(ends);
            // A branch that was moved to the other side has others.
            var outer = FindOuterTurns(ends, sources);
            if (_junctions.TryGetValue(point, out var known) && !(join.HasJunction && !known.Junction.IsDisposed
                && known.Ends.SequenceEqual(avenues) && known.Outer.SequenceEqual(outer))) Release(point);
            // Those that only end there do not go on into the others.
            if (join.HasJunction || join.AreIn.Contains(false)) Separate(point);
            SetCuts(plan.FindEnds(point), join);

            if (!join.HasJunction)
            {
                if (ends.Length == 2) Connect(ends[0], ends[1]);
                return null;
            }
            if (_junctions.ContainsKey(point))
            {
                known.Junction.Narrow = FindNarrow(ends, avenues);
                if (ends.Length > 2 && known.Junction.Branches.Count == 0) known.Junction.ReconnectLanes(avenues);
                return null;
            }

            // A road that only bends has no other one that crosses it, and none that branches off does so.
            var junction = new Junction { Narrow = FindNarrow(ends, avenues) };
            var roads = avenues.Where((_, i) => sources[i] < 0).ToArray();
            if (roads.Length == 2) junction.Through = (roads[0], roads[1]);
            junction.ConnectLanes(roads);
            junction.Branches = avenues.Where((_, i) => sources[i] >= 0).ToArray();
            for (int i = 0; i < ends.Length; i++)
                if (sources[i] >= 0) Branch(junction, ends[i], ends[sources[i]]);
            foreach (var (from, to) in outer) junction.AddLane(from, to);
            if (junction.Lanes.Count == 0)
            {
                junction.Dispose();
                foreach (var (stroke, side) in ends) stroke.Road.SetCut(side, 0f);
                return null;
            }

            _junctions.Add(point, new Meeting { Junction = junction, Ends = avenues, Outer = outer });
            return junction;
        }

        private static void SetCuts((BrushPlan.Stroke Stroke, SpineSide Side)[] ends, BrushJoin join)
        {
            foreach (var ((stroke, side), cut) in ends.Zip(join.Cuts, (end, cut) => (end, cut)))
            {
                // Only where a road was taken away the others can be too short.
                var other = stroke.Road.GetCut(side == SpineSide.Start ? SpineSide.End : SpineSide.Start);
                var room = stroke.Shape.Length - other - BrushPlan.MinLength;
                stroke.Road.SetCut(side, Math.Min(cut, Math.Max(room, 0f)));
            }
        }

        // The roads at the point from one of which nobody turns into the other. Where they end, a bent one can lead
        // somewhere else.
        private static HashSet<(AvenueEnd, AvenueEnd)> FindNarrow(
            (BrushPlan.Stroke Stroke, SpineSide Side)[] ends, AvenueEnd[] avenues)
        {
            var arms = ends.Select(end => end.Stroke.GetArm(end.Side)).ToArray();
            return arms.SelectMany((arm, i) => arms.Select((other, j) => (i, j)))
                .Where(pair => pair.i != pair.j && BrushJoin.IsNarrow(arms[pair.i], arms[pair.j]))
                .Select(pair => (avenues[pair.i], avenues[pair.j])).ToHashSet();
        }

        // Beside --------------------
        // Where roads come to some lanes of another one, only these lanes give a part of them to the Junction.
        private Junction Settle(
            INode<Vector2> point, (BrushPlan.Stroke Stroke, SpineSide Side)[] ends, BrushJoin join, BrushRoad host)
        {
            var (beside, avenue) = (join.Beside, host.Avenue);
            var avenues = ends.Select(end => end.Stroke.Road.Avenue.GetEnd(end.Side)).ToArray();
            var links = beside.Links.Select(link => (link.Road, link.Own.Side, link.Other.Side)).ToArray();
            var isKnown = _junctions.TryGetValue(point, out var known);
            if (isKnown && !(join.HasJunction && !known.Junction.IsDisposed && known.Opening?.Avenue == avenue
                && avenue.Openings.Contains(known.Opening) && known.Ends.SequenceEqual(avenues)
                && known.Links.SequenceEqual(links) && known.Opening.Gaps.Count == beside.Lanes.Count))
            {
                Release(point);
                isKnown = false;
            }

            PlaceOpenings(host);
            if (!isKnown) Separate(point);
            SetCuts(ends, join);
            if (isKnown || !join.HasJunction || !avenue.Spine.IsFit) return null;

            var start = host.GetCut(SpineSide.Start);
            var (from, to) = (beside.From - start, beside.To - start);
            var lanes = beside.Lanes.Select(track => Find(track, from, to)).ToArray();
            // Only where something was taken away there can be no room for it.
            if (from < Spine.MinGap || to > avenue.Spine.Length - Spine.MinGap || lanes.Contains(null)) return null;

            var opening = avenue.Open(from, to, lanes);
            var junction = new Junction
            {
                Through = (opening.GetEnd(SpineSide.End), opening.GetEnd(SpineSide.Start)),
                Branches = avenues.Where((_, i) => join.AreIn[i]).ToArray(),
            };
            var pairs = opening.Lanes;
            foreach (var (before, behind) in pairs) junction.AddLane(before, behind);
            foreach (var (road, own, other) in beside.Links)
            {
                var lane = own.Lane;
                var (before, behind) = pairs.First(pair =>
                    MathF.Abs(avenue.GetWay(pair.Before).From.Side - other.Side) < BrushPlan.LengthTolerance);
                if (own.IsLeaving) junction.AddLane(before, lane);
                else junction.AddLane(lane, behind);
            }

            _junctions.Add(point,
                new Meeting { Junction = junction, Ends = avenues, Opening = opening, Links = links });
            return junction;

            Lane Find(BrushArm.Track track, float from, float to) => avenue.Lanes.FirstOrDefault(lane =>
                avenue.GetWay(lane) is var way && MathF.Abs(way.From.Side - track.Side) < BrushPlan.LengthTolerance
                && way.From.Along <= from - Spine.MinGap && way.To.Along >= to + Spine.MinGap);
        }

        // All Openings of a road that others still come to, however the road has moved. They cannot be put to their
        // places one after another, because some of them would have to pass each other.
        private void PlaceOpenings(BrushRoad host)
        {
            if (host.Avenue.Openings.Count == 0) return;
            var (plan, start) = (new BrushPlan(_roads), host.GetCut(SpineSide.Start));
            host.Avenue.Place(_junctions.Where(each => each.Value.Opening?.Avenue == host.Avenue)
                .Select(each => (each.Value.Opening, plan.FindJoin(each.Key).Beside))
                .Where(each => each.Beside is { Lanes: { Count: > 0 } })
                .Select(each => (each.Opening, each.Beside.From - start, each.Beside.To - start)).ToArray());
        }

        private static void Branch(
            Junction junction,
            (BrushPlan.Stroke Stroke, SpineSide Side) branch,
            (BrushPlan.Stroke Stroke, SpineSide Side) source)
        {
            foreach (var pair in branch.Stroke.GetArm(branch.Side).FindPairs(source.Stroke.GetArm(source.Side)))
            {
                var (from, to) = GetTurn(pair);
                junction.AddLane(from, to);
            }
        }

        // Between the branches and the lanes outside of those that they go on from. Where the road ends, the lanes
        // beside a branch are left for another one.
        private static (Lane From, Lane To)[] FindOuterTurns(
            (BrushPlan.Stroke Stroke, SpineSide Side)[] ends, int[] sources) =>
            sources.Count(source => source < 0) != 2 ? Array.Empty<(Lane, Lane)>()
                : ends.Where((_, i) => sources[i] >= 0).Zip(sources.Where(source => source >= 0), (end, source) =>
                    end.Stroke.GetArm(end.Side).FindOuterPairs(ends[source].Stroke.GetArm(ends[source].Side)))
                    .SelectMany(pairs => pairs).Select(GetTurn).ToArray();

        private static (Lane From, Lane To) GetTurn((BrushArm.Track Own, BrushArm.Track Other) pair) =>
            pair.Own.IsLeaving ? (pair.Other.Lane, pair.Own.Lane) : (pair.Own.Lane, pair.Other.Lane);

        private void Release(INode<Vector2> point)
        {
            if (!_junctions.Remove(point, out var known)) return;
            known.Junction.Dispose();
            if (known.Opening is { Avenue: { IsDisposed: false } avenue } opening && avenue.Openings.Contains(opening))
                avenue.Close(opening);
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
