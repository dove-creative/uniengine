using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;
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

    // A road with two lanes each way. Only the table and the ends of the baseline are changed here, and the meshes are
    // made by a RoadMesh.
    internal class DemoScene : IDisposable
    {
        // Front --------------------
        public RoadEdit RoadEdit { get; }
        public BaselineShape BaselineShape { get; }
        public Road Road { get; }
        public RoadMesh RoadMesh { get; }

        // Baseline
        public PolySegment Baseline { get; }
        // Both ends.
        public IReadOnlyList<Node> Nodes { get; }

        // Mesh
        public Model Model { get; } = new();
        public MeshBuffer Mesh { get; } = new();

        // Internal
        private const float LaneWidth = 3f;
        private const float Transition = 6f;
        private const LaneDirection Forward = LaneDirection.Forward;
        private const LaneDirection Backward = LaneDirection.Backward;
        // Where the ends and handles are before the baseline is turned.
        private readonly IReadOnlyList<Vector2> _places;


        // Content --------------------
        // Construction
        public DemoScene(RoadEdit edit, BaselineShape shape)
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
            Baseline = new PolySegment(Nodes[0], Nodes[1], CreateShaper(shape));
            Baseline.Values[ShaperValues.TargetSegmentLength] = 0.5f;
            foreach (var place in _places.Skip(1).SkipLast(1)) Baseline.Handles.Add(new ControlHandle(place));

            Road = CreateRoad(edit, Baseline.Length);
            RoadMesh = new RoadMesh(Model, Road, Baseline);
            Refresh();
        }

        private static IShaper<Vector2> CreateShaper(BaselineShape shape) => shape switch
        {
            BaselineShape.Bend => new QuadraticBezierShaper(),
            BaselineShape.Wave => new CubicBezierShaper(),
            _ => new PolylineShaper(),
        };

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
        public void Turn(Node end, Vector2 position)
        {
            var other = Nodes[0] == end ? Nodes[1] : Nodes[0];
            var way = position - other.Position;
            if (way.Length() < 1f) return;

            var (center, start) = end == Nodes[1] ? (_places[0], _places[^1]) : (_places[^1], _places[0]);
            var turn = Matrix3x2.CreateRotation(MathF.Atan2(way.Y, way.X) - GetAngle(start - center));
            var origin = other.Position;

            // The ends and handles move one after another, and the meshes follow at the end.
            using (RoadMesh.Structure.Edit())
            {
                end.Position = GetPlace(start);
                for (int i = 0; i < Baseline.Handles.Count; i++)
                    Baseline.Handles[i].Position = GetPlace(_places[i + 1]);
            }

            Refresh();

            Vector2 GetPlace(Vector2 place) => origin + Vector2.Transform(place - center, turn);
            static float GetAngle(Vector2 direction) => MathF.Atan2(direction.Y, direction.X);
        }

        private void Refresh()
        {
            Mesh.Clear();
            Model.WriteTo(Mesh);
        }

        // Lifetime --------------------
        public void Dispose()
        {
            RoadMesh.Dispose();
            Model.Dispose();
            var handles = Baseline.Handles.ToArray();
            Baseline.Dispose();
            foreach (var handle in handles) handle.Dispose();
            foreach (var node in Nodes) node.Dispose();
        }
    }
}
