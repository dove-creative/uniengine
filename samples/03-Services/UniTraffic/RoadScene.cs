using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.LineCraft;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // The edit of the lane table. Each road has only one of them.
    internal enum RoadEdit
    {
        Cover,
        DropOuter,
        Insert,
        DropInner,
    }

    internal enum BaselineShape
    {
        Straight,
        Bend,
        Wave,
    }

    // A road with two lanes each way, which turns around either of its ends.
    internal class RoadScene : DemoScene
    {
        // Front --------------------
        public override Vector2 Size => new(66f, 33f);
        public RoadEdit RoadEdit { get; }
        public BaselineShape BaselineShape { get; }
        public Road Road { get; }
        public RoadMesh RoadMesh { get; }

        // Baseline
        public Segment Baseline { get; }
        public override IReadOnlyList<IReadOnlySegment<Vector2, float>> Baselines => new[] { Baseline };
        // Both ends.
        public override IReadOnlyList<Node> Nodes { get; }
        public override IReadOnlyList<Structure> Structures => new[] { RoadMesh.Structure };

        // Internal
        private const float Transition = 6f;
        private const LaneDirection Forward = LaneDirection.Forward;
        private const LaneDirection Backward = LaneDirection.Backward;
        // Where the ends and handles are before the baseline is turned.
        private readonly IReadOnlyList<Vector2> _places;
        private readonly ControlHandle[] _handles;


        // Content --------------------
        // Construction
        public RoadScene(RoadEdit edit, BaselineShape shape)
        {
            (RoadEdit, BaselineShape) = (edit, shape);
            _places = shape switch
            {
                BaselineShape.Bend => new[] { new Vector2(-28f, -9f), new Vector2(0f, 21f), new Vector2(28f, -9f) },
                BaselineShape.Wave => new[]
                {
                    new Vector2(-28f, -8f), new Vector2(-2f, -8f), new Vector2(2f, 8f), new Vector2(28f, 8f),
                },
                _ => new[] { new Vector2(-30f, 0f), new Vector2(30f, 0f) },
            };
            Nodes = new[] { new Node(_places[0]), new Node(_places[^1]) };
            _handles = _places.Skip(1).SkipLast(1).Select(place => new ControlHandle(place)).ToArray();
            Baseline = new Segment(Nodes[0], Nodes[1], CreateEntry());

            Road = CreateRoad(edit, Baseline.Length);
            RoadMesh = new RoadMesh(Model, Road, Baseline);
            Refresh();
        }

        // A straight baseline needs none.
        private ShaperEntry<Vector2> CreateEntry()
        {
            if (BaselineShape == BaselineShape.Straight) return null;

            Shaper shaper = BaselineShape == BaselineShape.Bend ? new QuadraticBezierShaper() : new CubicBezierShaper();
            var entry = shaper.CreateEntry();
            entry.Values[ShaperValues.TargetSegmentLength] = 0.5f;
            foreach (var handle in _handles) entry.Handles.Add(handle);
            return entry;
        }

        // ← ← ‖ → →, where the baseline runs along the center line.
        private static Road CreateRoad(RoadEdit edit, float length)
        {
            var road = new Road(length, LaneWidth, new Pivot(2), Backward, Backward, Forward, Forward);
            var (from, to) = (length * 0.31f, length * 0.73f);
            if (edit == RoadEdit.Cover) road.Cover(2, from, to, Transition, Cap.Linear);
            else if (edit == RoadEdit.Insert) road.Insert(2, from, to, Transition, Cap.Linear);
            else road.Drop(edit == RoadEdit.DropOuter ? 3 : 2, length * 0.65f, Transition);

            return road;
        }

        // Edit --------------------
        // Turns the baseline around its other end, until it runs toward a position. It keeps its shape and length.
        protected override void TurnBaseline(Node end, Vector2 position)
        {
            var other = Nodes[0] == end ? Nodes[1] : Nodes[0];
            var way = position - other.Position;
            if (way.Length() < 1f) return;

            var (center, start) = end == Nodes[1] ? (_places[0], _places[^1]) : (_places[^1], _places[0]);
            var turn = Matrix3x2.CreateRotation(MathF.Atan2(way.Y, way.X) - GetAngle(start - center));
            var origin = other.Position;

            end.Position = GetPlace(start);
            for (int i = 0; i < _handles.Length; i++) _handles[i].Position = GetPlace(_places[i + 1]);

            Vector2 GetPlace(Vector2 place) => origin + Vector2.Transform(place - center, turn);
            static float GetAngle(Vector2 direction) => MathF.Atan2(direction.Y, direction.X);
        }

        // Lifetime --------------------
        public override void Dispose()
        {
            RoadMesh.Dispose();
            Model.Dispose();
            Baseline.Dispose();
            foreach (var handle in _handles) handle.Dispose();
            foreach (var node in Nodes) node.Dispose();
        }
    }
}
