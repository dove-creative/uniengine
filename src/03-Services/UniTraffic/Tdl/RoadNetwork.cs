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

        // Questions --------------------
        public BrushRoad Find(IReadOnlySegment<Vector2> line) => _roads.Find(road => road.LiesOn(line));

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
            if (from.Point != null && from.Point == to.Point || from.Road != null && from.Road == to.Road
                || !IsFree(from) || !IsFree(to)) return false;

            var plan = new BrushPlan(_roads);
            foreach (var place in new[] { from, to })
                if (place.Road != null) plan.Divide(place.Road, place.Point, place.Position);
            plan.Add(from.Point, to.Point, to.Position - from.Position, template);

            var points = new[] { from.Point, to.Point };
            return plan.Fits(points) && points.All(point => plan.FindJoin(point).LeadsOn);
        }

        private bool IsFree(Place place) => place.Road is { } road
            ? road.IsPlain && IsFree(road.From) && IsFree(road.To) : place.Point == null || IsFree(place.Point);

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
            var cut = new BrushPlan(_lines.Where(each => each.IsPresent)).FindCut(line, side);
            return point.Position + Vector2.Normalize(side == SpineSide.Start ? way : -way) * cut;
        }

        // The point where a Junction lies, or null.
        public INode<Vector2> FindPoint(Junction junction) =>
            _junctions.FirstOrDefault(each => each.Value.Junction == junction).Key;

        // Says why there cannot be roads on the lines as a text has left them, or null. The roads themselves are still
        // as they were before it.
        public string FindFault(IReadOnlyCollection<object> touched)
        {
            var lines = _lines.Where(line => line.IsPresent).ToArray();
            var added = lines.Where(line => !_roads.Contains(line.Road)).ToArray();
            foreach (var line in added)
            {
                foreach (var point in new[] { line.From, line.To })
                    if ((point as ISegmentPin)?.AnchorSegment is RoadLine other) return
                        $"{GetName(point)} is only attached to {GetName(other)}. The roads meet there after "
                        + $"SPLIT {GetName(other)} AT {GetName(point)}.";

                if (line.Source is { Road: { } source } && !source.IsPlain)
                    return $"The lanes of {GetName(line.Source)} do not all go through, so it cannot be split.";
                var points = line.Source?.Road is { } divided
                    ? new[] { divided.From, divided.To } : new[] { line.From, line.To };
                foreach (var point in points)
                    if (!IsFree(point)) return $"Other lanes are connected at {GetName(point)}.";
            }

            // Where the roads are not like before. The rest was good enough already.
            var changed = new HashSet<INode<Vector2>>();
            foreach (var line in lines)
            {
                if (added.Contains(line))
                {
                    changed.Add(line.From);
                    if (line.Source == null) changed.Add(line.To);
                    continue;
                }

                if (line.From != line.Road.From) changed.Add(line.From);
                if (line.To != line.Road.To) changed.Add(line.To);
                if (new[] { line.From, line.To }.Any(point =>
                    line.Road.HasMoved(point) && (point is ISegmentPin || touched.Contains(point))))
                {
                    changed.Add(line.From);
                    changed.Add(line.To);
                }
            }

            var plan = new BrushPlan(lines);
            if (plan.FindFault(changed) is { } fault)
            {
                if (fault.Road is not { } road)
                    return $"Two roads are less than 30 degrees from each other at {GetName(fault.Point)}.";
                return $"{GetName(road.Line)} is {Write(road.Way.Length())} long, but needs {Write(fault.Needed)} "
                    + "with its corners.";
            }

            foreach (var line in added.Where(line => line.Source == null))
                foreach (var point in new[] { line.From, line.To })
                    if (!plan.FindJoin(point).LeadsOn)
                        return $"No vehicle can go on between {GetName(line)} and the others at {GetName(point)}.";

            return null;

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
            var points = gone.Concat(changed).SelectMany(road => new[] { road.From, road.To }).ToList();
            var left = gone.SelectMany(road => new[] { road.From, road.To }).Concat(changed.SelectMany(road => new[]
            {
                road.Line.From != road.From ? road.From : null, road.Line.To != road.To ? road.To : null,
            })).Where(point => point != null).Distinct().ToArray();
            foreach (var point in left)
            {
                Release(point);
                Separate(point);
            }

            foreach (var road in gone) _roads.Remove(road);
            foreach (var road in changed) road.Follow();
            foreach (var line in added) Draw(line);
            points.AddRange(changed.Concat(added.Select(line => line.Road))
                .SelectMany(road => new[] { road.From, road.To }));

            return new Changes
            {
                Erased = gone.Select(road => road.Avenue).ToArray(),
                Drawn = _roads.Where(road => added.Contains(road.Line)).Select(road => road.Avenue).ToArray(),
                Joined = Settle(points.Distinct().ToArray()),
            };
        }

        // A road that comes back is the same one as before, and also stands where it was.
        private void Draw(RoadLine line)
        {
            if (line.Road == null)
            {
                var road = new BrushRoad(line);
                line.Road = road;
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
            foreach (var junction in Settle(new[] { road.From, road.To })) Joined?.Invoke(junction);
        }

        // Without a text. Nothing moves when a road would get too short or come too near to the next one.
        public bool TryMove(Node point, Vector2 position, out Junction[] joined)
        {
            joined = Array.Empty<Junction>();
            var plan = new BrushPlan(_roads, point, position);
            var points = plan.FindEnds(point).SelectMany(end => new[] { end.Stroke.From, end.Stroke.To })
                .Distinct().ToArray();
            if (points.Length == 0) throw new ArgumentException("No road ends there.", nameof(point));
            if (!plan.Fits(points)) return false;

            // All roads are long enough on the way there, too.
            Shorten(plan, points);
            point.Position = position;
            foreach (var road in _roads.Where(road => road.HasMoved(point))) road.Follow();
            joined = Settle(points);

            return true;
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
                if (ends.Length > 2) known.Junction.ReconnectLanes(avenues);
                return null;
            }

            // A road that only bends has no other one that crosses it.
            var junction = new Junction();
            if (ends.Length == 2) junction.Through = (avenues[0], avenues[1]);
            junction.ConnectLanes(avenues);
            if (junction.Lanes.Count == 0)
            {
                junction.Dispose();
                return null;
            }

            _junctions.Add(point, (junction, avenues));
            return junction;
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
