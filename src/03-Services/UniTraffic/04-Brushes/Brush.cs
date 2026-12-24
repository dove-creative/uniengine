using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Draws straight Avenues on the ground from point to point. The Creator puts the points and the lines between
    /// them, and the Brush lays the lanes of its Template beside each line. Roads that meet at a point go on into each
    /// other. Where they turn, or more than two of them meet, the Avenues end before the point, and a Junction leads
    /// from one to the others.
    /// </summary>
    public class Brush : IDisposable
    {
        // Front --------------------
        /// <summary>
        /// The kind of the next road. Those that are there already stay as they are.
        /// </summary>
        public Template Template
        {
            get => _template;
            set => _template = value ?? throw new ArgumentNullException(nameof(value));
        }
        /// <summary>
        /// Starts, confirms and cancels the points. It refuses a point to which no road can be drawn, but takes every
        /// first one.
        /// </summary>
        public ILinearGeometricNetworkCreator<Vector2> Creator { get; }
        /// <summary>
        /// Whether a road can be drawn to the place that the Creator has detected last, or can start there.
        /// </summary>
        public bool CanDraw
        {
            get
            {
                if (!Creator.IsCreating) return false;
                var place = Read(Creator.CurrentDetection);
                return Creator.AnchorNode == null
                    ? IsFree(place)
                    : place.Point != Creator.AnchorNode && CanLay(Read(Creator.AnchorNode), place);
            }
        }

        // Events
        /// <summary>
        /// Raised with each new road. The Avenue, its line and the points belong to the subscriber. The Spine follows
        /// a Clip of the line, which leaves out what a Junction needs. When the Avenue or the line is disposed, the
        /// other roads at its points are joined again without it. A road that is divided for another one keeps its
        /// Avenue up to there, and the rest is a new road.
        /// </summary>
        public event Action<Avenue> Drawn;
        /// <summary>
        /// Raised with each new Junction, after the roads that meet there. The Brush disposes it when other roads meet
        /// there, or when they do not need one any more.
        /// </summary>
        public event Action<Junction> Joined;

        // Internal --------------------
        private const float PlaceTolerance = 0.001f;
        // In the order in which they were drawn. The halves of a divided one are next to each other.
        private readonly List<BrushRoad> _roads = new();
        private readonly Dictionary<INode<Vector2>, (Junction Junction, AvenueEnd[] Ends)> _junctions = new();
        // Points that were put on a road, which is divided there as soon as another one is drawn.
        private readonly Dictionary<INode<Vector2>, BrushRoad> _touched = new();
        private Template _template;

        private readonly struct Place
        {
            // Null where nothing is yet.
            public readonly INode<Vector2> Point;
            public readonly Vector2 Position;
            // One that goes on there on both sides, and has no point there yet.
            public readonly BrushRoad Road;

            public Place(INode<Vector2> point, Vector2 position, BrushRoad road) =>
                (Point, Position, Road) = (point, position, road);
        }


        // Content --------------------
        // Construction
        /// <summary>
        /// The Brush asks for the place that is pointed at now, together with the point that is there already, or with
        /// the line of the road that is there.
        /// </summary>
        public Brush(Template template, Func<Detection<Vector2>> getCurrentDetection)
        {
            Template = template;
            Creator = new LinearGeometricNetworkCreator<Vector2>(getCurrentDetection, CreateNode, CreateLine);
            Creator.Created += Draw;
        }

        // Drawing --------------------
        private bool CreateNode(Detection<Vector2> detection, out INode<Vector2> node)
        {
            foreach (var point in _touched.Keys.Where(point => point != Creator.AnchorNode).ToArray())
                _touched.Remove(point);

            var place = Read(detection);
            node = new Node(place.Position);
            if (place.Road != null) _touched.Add(node, place.Road);
            return true;
        }

        private bool CreateLine(INode<Vector2> from, INode<Vector2> to, out IReadOnlySegment<Vector2> line)
        {
            line = CanLay(Read(from), Read(to)) ? new Segment((INode)from, (INode)to) : null;
            return line != null;
        }

        private void Draw(NetworkCreation<Vector2> creation)
        {
            // The first point has no line yet.
            if (creation.Segment == null) return;

            var line = (Segment)creation.Segment;
            var halves = new[] { Read(line.From), Read(line.To) }.Where(place => place.Road != null)
                .Select(place => Divide(place.Road, place.Point)).ToArray();
            _touched.Clear();
            var road = new BrushRoad(line, Template);
            Keep(road, _roads.Count);
            var junctions = Settle(halves.Select(half => half.To).Append(road.From).Append(road.To));

            foreach (var each in halves.Append(road)) Drawn?.Invoke(each.Avenue);
            foreach (var junction in junctions) Joined?.Invoke(junction);
        }

        // Places --------------------
        private Place Read(Detection<Vector2> detection)
        {
            if (detection.Node != null) return Read(detection.Node);
            var road = _roads.Find(road => road.LiesOn(detection.Segment));
            var position = road?.GetNearest(detection.Position) ?? detection.Position;
            return new Place(null, position, road);
        }

        // The road can have moved away from the point in the meantime.
        private Place Read(INode<Vector2> point) => new(point, point.Position,
            _touched.TryGetValue(point, out var road) && _roads.Contains(road)
                && Vector2.Distance(road.GetNearest(point.Position), point.Position) <= PlaceTolerance ? road : null);

        // Whether another road can go on from a place. Lanes there that were connected without the Brush are left
        // alone.
        private bool IsFree(Place place)
        {
            if (place.Road is { } road)
                return road.IsPlain && IsFree(Read(road.From)) && IsFree(Read(road.To));

            if (place.Point == null) return true;
            var ends = new BrushPlan(_roads).FindEnds(place.Point);
            var junction = _junctions.TryGetValue(place.Point, out var known) ? known.Junction : null;
            return ends.SelectMany(end => end.Stroke.GetArm(end.Side).Tracks)
                .SelectMany(track => Lane.FindAt(track.Node)).All(lane => lane.Avenue == null
                    ? lane.Junction == junction
                    : ends.Any(end => end.Stroke.Road.Avenue == lane.Avenue));
        }

        // Whether a road fits between two places.
        private bool CanLay(Place from, Place to)
        {
            if (from.Road != null && from.Road == to.Road || !IsFree(from) || !IsFree(to)) return false;

            var plan = new BrushPlan(_roads);
            foreach (var place in new[] { from, to })
                if (place.Road != null) plan.Divide(place.Road, place.Point, place.Position);
            plan.Add(from.Point, to.Point, to.Position - from.Position, Template);

            var points = new[] { from.Point, to.Point };
            return plan.Fits(points) && points.All(point => plan.FindJoin(point).LeadsOn);
        }

        // Points --------------------
        // Joins the roads at some points as they lie now. Returns the Junctions that were not there before.
        private Junction[] Settle(IEnumerable<INode<Vector2>> points) =>
            points.Distinct().Select(Settle).Where(junction => junction != null).ToArray();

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

        // Roads --------------------
        private void Keep(BrushRoad road, int index)
        {
            _roads.Insert(index, road);
            road.Avenue.Ended += () => Forget(road);
        }

        // Returns the part behind the point, which is not joined with anything yet.
        private BrushRoad Divide(BrushRoad road, INode<Vector2> point)
        {
            Release(road.To);
            Separate(road.To);
            var rest = road.Divide(point);
            Keep(rest, _roads.IndexOf(road) + 1);

            return rest;
        }

        // The Avenue has ended.
        private void Forget(BrushRoad road)
        {
            _roads.Remove(road);
            road.Dispose();
            foreach (var junction in Settle(new[] { road.From, road.To })) Joined?.Invoke(junction);
        }

        // Edit --------------------
        /// <summary>
        /// Moves a point of its roads, which follow. Nothing moves when a road would get too short or turn too far
        /// away from the next one. Where more than two roads meet, their lanes are connected by the rule again.
        /// </summary>
        public bool TryMove(Node point, Vector2 position)
        {
            if (point == null) throw new ArgumentNullException(nameof(point));
            var plan = new BrushPlan(_roads, point, position);
            var points = plan.FindEnds(point).SelectMany(end => new[] { end.Stroke.From, end.Stroke.To })
                .Distinct().ToArray();
            if (points.Length == 0) throw new ArgumentException("No road of the Brush ends there.", nameof(point));
            if (!plan.Fits(points)) return false;

            // All roads are long enough on the way there, too.
            foreach (var place in points)
                foreach (var ((stroke, side), cut) in
                    plan.FindEnds(place).Zip(plan.FindJoin(place).Cuts, (end, cut) => (end, cut)))
                    stroke.Road.SetCut(side, Math.Min(stroke.Road.GetCut(side), cut));
            point.Position = position;
            foreach (var junction in Settle(points)) Joined?.Invoke(junction);

            return true;
        }

        // Lifetime
        /// <summary>
        /// Ends the Creator. The roads stay, and are still joined again when one of them ends.
        /// </summary>
        public void Dispose()
        {
            Creator.Created -= Draw;
            Creator.Dispose();
        }
    }
}
