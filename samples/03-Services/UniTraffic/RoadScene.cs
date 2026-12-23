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

    // A road with two lanes each way, which turns around either of its ends. Where lanes leave it, they go on in an
    // Avenue of their own.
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
            .SelectMany((avenue, i) => avenue.Lanes.Select(lane => ((char)('A' + i), lane))).ToArray();

        // Internal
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
                AddBranch(outer.End, true, 14f, outer);
            }
            else if (Kind == RoadKind.Forks)
            {
                AddBranch(Road.Spine.AddNode((length, LaneWidth)), true, 14f, inner, outer);
                AddBranch(Road.Spine.AddNode((length, -LaneWidth)), false, 14f, lefts);
            }
            else
            {
                var rest = Road.Split(outer, length * 0.6f);
                Road.RemoveLane(outer);
                AddBranch(rest.Start, true, -14f, rest);
            }
        }

        // One lane in three pieces that share their Nodes. The middle one goes over to the side.
        private void AddMovingLane(float length)
        {
            var nodes = new[] { (0f, 0.5f), (0.35f, 0.5f), (0.65f, 1.5f), (1f, 1.5f) }
                .Select(place => Road.Spine.AddNode((place.Item1 * length, place.Item2 * LaneWidth))).ToArray();
            for (int i = 1; i < nodes.Length; i++) Road.AddLane(nodes[i - 1], nodes[i], LaneWidth);
        }

        // Another Avenue goes on with some lanes from a Node of the road. It turns away to one side, ahead of the Node,
        // or behind it with a negative way.
        private void AddBranch(Node node, bool isRight, float way, params Lane[] lanes)
        {
            var forward = Road.Spine.GetDirection(Road.Spine.GetPlace(node).Along);
            var outward = new Vector2(forward.Y, -forward.X) * (isRight ? 1f : -1f);
            var (corner, far) = (
                node.Position + forward * way, CreateNode(node.Position + forward * way * 1.9f + outward * 11f));

            var branch = Add(new Avenue(way > 0f ? CreateLine(node, far, corner) : CreateLine(far, node, corner)));
            foreach (var lane in lanes) branch.Continue(lane);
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
