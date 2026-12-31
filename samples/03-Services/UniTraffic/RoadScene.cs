using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    internal enum RoadKind
    {
        OuterEnds,
        InnerGap,
        MovesOver,
        Leaves,
        Forks,
        Joins,
    }

    internal enum SpineShape
    {
        Straight,
        Bend,
        Wave,
    }

    // A road with two lanes each way, which turns around either of its ends. Where lanes leave it, they go on through a
    // Junction into an Avenue of their own.
    internal class RoadScene : DemoScene
    {
        // Front --------------------
        public override Vector2 Size => Kind == RoadKind.Forks ? new(76f, 44f) : new(66f, 36f);
        public RoadKind Kind { get; }
        public SpineShape Shape { get; }
        public Avenue Road { get; }
        // Both ends of the Spine.
        public override IReadOnlyList<Node> Nodes { get; }
        // The first Avenue is A, and the other ones are B and C.
        public override IReadOnlyList<(char Group, Lane Lane)> Lanes => Avenues
            .SelectMany((avenue, i) => avenue.Lanes.Select(lane => ((char)('A' + i), lane)))
            .Concat(_junction?.Lanes.Select(lane => ('C', lane)) ?? Array.Empty<(char, Lane)>()).ToArray();

        // Internal
        // How far behind the place where lanes leave the road their own Avenue begins, on the way to the corner there
        // and behind it.
        private const float BranchReach = 6f;
        // Where lanes leave the road or come to it.
        private Junction _junction;
        // Everything that turns with the Spine, with its place before that.
        private readonly List<(Vector2 Place, Action<Vector2> Move)> _places = new();
        private readonly Vector2 _start;
        private readonly Vector2 _end;


        // Content --------------------
        // Construction
        public RoadScene(RoadKind kind, SpineShape shape)
        {
            (Kind, Shape) = (kind, shape);
            var line = shape switch
            {
                // Away from the side where lanes leave the road.
                SpineShape.Bend => new[] { new Vector2(-28f, 9f), new Vector2(0f, -21f), new Vector2(28f, 9f) },
                SpineShape.Wave => new[]
                {
                    new Vector2(-28f, -8f), new Vector2(-2f, -8f), new Vector2(2f, 8f), new Vector2(28f, 8f),
                },
                _ => new[] { new Vector2(-30f, 0f), new Vector2(30f, 0f) },
            };
            // A road that forks leaves room for both of its branches.
            if (kind == RoadKind.Forks)
            {
                var aside = new Vector2(17f, shape == SpineShape.Bend ? 9f : 0f);
                line = line.Select(place => place * new Vector2(0.55f, 0.4f) - aside).ToArray();
            }
            (_start, _end) = (line[0], line[^1]);
            Nodes = new[] { CreateNode(_start), CreateNode(_end) };

            Road = Add(new Avenue(CreateLine(Nodes[0], Nodes[1], line[1..^1])));
            AddLanes(Road.Spine.Length);
            Refresh();
        }

        // ← ← ‖ → →, where the Spine is the center line.
        private void AddLanes(float length)
        {
            if (Kind == RoadKind.MovesOver)
            {
                Road.AddLane(Backward, -0.5f * LaneWidth, LaneWidth);
                AddMovingLane(length);
                return;
            }

            var lefts = new[] { 1.5f, 0.5f }.Select(side => Road.AddLane(Backward, -side * LaneWidth, LaneWidth))
                .ToArray();
            var inner = Road.AddLane(Forward, 0.5f * LaneWidth, LaneWidth);
            var outer = Road.AddLane(Forward, 1.5f * LaneWidth, LaneWidth);

            if (Kind == RoadKind.OuterEnds) Road.RemoveLane(Road.Split(outer, length * 0.65f));
            else if (Kind == RoadKind.InnerGap)
            {
                Road.Split(inner, length * 0.73f);
                Road.RemoveLane(Road.Split(inner, length * 0.31f));
            }
            else if (Kind == RoadKind.Leaves)
            {
                Road.RemoveLane(Road.Split(outer, length * 0.4f));
                AddBranches((Road.Open(SpineSide.End, outer).GetEnd(SpineSide.End), true, 14f, new[] { outer }));
            }
            else if (Kind == RoadKind.Forks)
            {
                var end = Road.GetEnd(SpineSide.End);
                AddBranches((end, true, 14f, new[] { inner, outer }), (end, false, 14f, lefts));
            }
            else
            {
                var rest = Road.Split(outer, length * 0.6f);
                Road.RemoveLane(outer);
                AddBranches((Road.Open(SpineSide.Start, rest).GetEnd(SpineSide.Start), true, -14f, new[] { rest }));
            }
        }

        // One lane in three pieces that share their Nodes. The middle one goes over to the side.
        private void AddMovingLane(float length)
        {
            var nodes = new[] { (0f, 0.5f), (0.35f, 0.5f), (0.65f, 1.5f), (1f, 1.5f) }
                .Select(place => Road.Spine.AddNode((place.Item1 * length, place.Item2 * LaneWidth))).ToArray();
            for (int i = 1; i < nodes.Length; i++) Road.AddLane(nodes[i - 1], nodes[i], LaneWidth);
        }

        // Other Avenues go on with some lanes from an end of them. Each one turns away to one side, ahead of the end, or
        // behind it with a negative way.
        private void AddBranches(params (AvenueEnd End, bool IsRight, float Way, Lane[] Lanes)[] branches)
        {
            _junction = new Junction();
            var ends = new List<AvenueEnd>();
            foreach (var (end, isRight, way, lanes) in branches)
            {
                var nodes = lanes.Select(lane => end.Inbound.Contains(lane) ? lane.End : lane.Start).ToArray();
                var middle = nodes.Aggregate(Vector2.Zero, (sum, node) => sum + node.Position) / nodes.Length;
                var forward = Road.Spine.GetDirection(Road.Spine.GetPlace(nodes[0]).Along);
                var outward = new Vector2(forward.Y, -forward.X) * (isRight ? 1f : -1f);
                var (corner, far) = (middle + forward * way, middle + forward * way * 1.9f + outward * 11f);
                var near = CreateNode(corner + Vector2.Normalize(far - corner) * BranchReach);

                // It lies the same way around as the road.
                var line = way > 0f ? CreateLine(near, CreateNode(far)) : CreateLine(CreateNode(far), near);
                var branch = Add(new Avenue(line));
                ends.Add(branch.GetEnd(way > 0f ? SpineSide.Start : SpineSide.End));
                var sides = lanes.Select(lane => Road.Spine.GetPlace(lane.Start).Side).ToArray();
                foreach (var (lane, side) in lanes.Zip(sides))
                {
                    var added = branch.AddLane(Road.GetDirection(lane), side - sides.Average(), LaneWidth);
                    if (end.Inbound.Contains(lane)) _junction.AddLane(lane, added);
                    else _junction.AddLane(added, lane);
                }
            }

            // At the end of the road there is nothing else to go on into.
            if (branches.Length > 1) _junction.Branches = ends;
            Designs.Add(_junction);
        }

        // Lines --------------------
        private Node CreateNode(Vector2 place)
        {
            var node = new Node(place);
            _places.Add((place, position => node.Position = position));
            return node;
        }

        // A straight one needs no corners.
        private Segment CreateLine(Node from, Node to, params Vector2[] corners)
        {
            if (corners.Length == 0) return new Segment(from, to);

            Shaper shaper = corners.Length == 1 ? new QuadraticBezierShaper() : new CubicBezierShaper();
            var entry = shaper.CreateEntry();
            entry.Values[ShaperValues.TargetSegmentLength] = 0.5f;
            foreach (var corner in corners)
            {
                var handle = new ControlHandle(corner);
                _places.Add((corner, position => handle.Position = position));
                entry.Handles.Add(handle);
            }

            return new Segment(from, to, entry);
        }

        // Edit --------------------
        // Turns the Spine around its other end, until it runs toward a position. It keeps its shape and length.
        protected override void Move(Node end, Vector2 position)
        {
            var isEnd = end == Nodes[1];
            var origin = Nodes[isEnd ? 0 : 1].Position;
            var way = position - origin;
            if (way.Length() < 1f) return;

            var (center, start) = isEnd ? (_start, _end) : (_end, _start);
            var turn = Matrix3x2.CreateRotation(GetAngle(way) - GetAngle(start - center));
            foreach (var (place, move) in _places) move(origin + Vector2.Transform(place - center, turn));

            static float GetAngle(Vector2 direction) => MathF.Atan2(direction.Y, direction.X);
        }
    }
}
