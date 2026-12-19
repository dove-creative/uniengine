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
    internal enum JunctionKind
    {
        Wide,
        Crossing,
        Uneven,
        ThreeWay,
        Through,
        FiveWay,
        Zone,
    }

    // Straight roads around the middle of a junction. Each one turns around the middle by its outer end, as far as its
    // neighbors leave room.
    internal class JunctionScene : DemoScene
    {
        // Front --------------------
        public override Vector2 Size => new(2f * (_arms.Max(arm => arm.Distance) + RoadLength) + 6f);
        public JunctionKind Kind { get; }
        public Junction Junction { get; } = new();
        public JunctionLines Lines { get; }
        public JunctionMesh JunctionMesh { get; }

        // Roads
        public override IReadOnlyList<IReadOnlySegment<Vector2, float>> Baselines =>
            _arms.Select(arm => arm.Baseline).ToArray();
        // The outer ends.
        public override IReadOnlyList<Node> Nodes => _arms.Select(arm => (Node)arm.Baseline.From).ToArray();
        public override IReadOnlyList<(char Road, PolySegment Path)> Ways => Junction.Links
            .Select(link => (_arms.First(arm => arm.Lines.Road == link.FromArm.Road).Name, Lines.GetPath(link)))
            .ToArray();
        public override IReadOnlyList<Structure> Structures { get; }

        // Internal
        // A dashed line comes back every 6 m, so it ends with a gap before the junction.
        private const float RoadLength = 18f;
        private const float Shoulder = 1f;
        // Between the corners of two neighbors.
        private const float LeastRoom = 1f;
        private readonly ArmView[] _arms;

        // A road that ends at the junction.
        private class ArmView
        {
            public char Name;
            // Where it lies, seen from the middle, in degrees.
            public float Angle;
            // From the middle to its end.
            public float Distance;
            public int In;
            public int Out;
            public LinearSegment Baseline;
            public RoadLines Lines;
            public float Half => (In + Out) * LaneWidth / 2f + Shoulder;
        }


        // Content --------------------
        // Construction
        public JunctionScene(JunctionKind kind)
        {
            Kind = kind;
            _arms = CreateArms(kind);
            foreach (var arm in _arms) AddRoad(arm);
            if (kind == JunctionKind.Through) Junction.Through = (Junction.Arms[0], Junction.Arms[2]);
            Junction.ConnectLanes();
            foreach (var guide in GetGuides(kind)) Junction.AddGuide(Find(guide[0]), Find(guide[1]));

            Lines = new JunctionLines(Junction, _arms.Select(arm => arm.Lines).ToArray());
            JunctionMesh = new JunctionMesh(Model, Lines);
            var meshes = _arms.Select(arm => new RoadMesh(Model, arm.Lines).Structure).Append(JunctionMesh.Structure);
            // Nobody stops in the middle of a road that goes on.
            if (kind != JunctionKind.Through) meshes = meshes.Append(new CenterBox(Model, Lines).Structure);
            Structures = meshes.ToArray();
            Refresh();

            Arm Find(char name) => Junction.Arms[Array.FindIndex(_arms, arm => arm.Name == name)];
        }

        // The number of lanes into the junction and out of it.
        private static ArmView[] CreateArms(JunctionKind kind) => kind switch
        {
            JunctionKind.Wide => new[]
            {
                Create('W', 180f, 10f, 2, 2), Create('N', 90f, 10f, 2, 2),
                Create('E', 0f, 10f, 2, 2), Create('S', 270f, 10f, 2, 2),
            },
            JunctionKind.Uneven => new[]
            {
                Create('W', 180f, 7f, 2, 1), Create('N', 90f, 8.5f, 1, 1),
                Create('E', 0f, 7f, 2, 1), Create('S', 270f, 8.5f, 1, 1),
            },
            JunctionKind.ThreeWay => new[]
            {
                Create('W', 180f, 7f, 2, 2), Create('N', 90f, 10f, 1, 1), Create('E', 0f, 7f, 2, 2),
            },
            JunctionKind.Through => new[]
            {
                Create('W', 180f, 7.5f, 2, 2), Create('N', 90f, 10f, 1, 1), Create('E', 0f, 7.5f, 2, 2),
            },
            JunctionKind.FiveWay => new[]
            {
                Create('W', 180f, 14f, 1, 1), Create('A', 108f, 14f, 2, 1), Create('B', 36f, 14f, 3, 2),
                Create('C', 324f, 14f, 2, 2), Create('D', 252f, 14f, 2, 2),
            },
            _ => new[]
            {
                Create('W', 180f, 7f, 2, 2), Create('N', 90f, 10f, 1, 1),
                Create('E', 0f, 7f, 2, 2), Create('S', 270f, 10f, 1, 1),
            },
        };

        private static ArmView Create(char name, float angle, float distance, int inbound, int outbound) => new()
        {
            Name = name,
            Angle = angle,
            Distance = distance,
            In = inbound,
            Out = outbound,
        };

        private static string[] GetGuides(JunctionKind kind) => kind switch
        {
            JunctionKind.ThreeWay => new[] { "WN" },
            JunctionKind.Through => Array.Empty<string>(),
            JunctionKind.FiveWay => new[] { "WA", "DW", "BC" },
            JunctionKind.Zone => new[] { "WN", "WE", "SE" },
            _ => new[] { "WN", "ES" },
        };

        // The baseline is the center line, and the lanes out of the junction lie on its left.
        private void AddRoad(ArmView arm)
        {
            var lanes = Enumerable.Repeat(LaneDirection.Backward, arm.Out)
                .Concat(Enumerable.Repeat(LaneDirection.Forward, arm.In)).ToArray();
            var road = new Road(RoadLength, LaneWidth, new Pivot(arm.Out), lanes) { Shoulder = Shoulder };
            if (Kind == JunctionKind.Zone && arm.Name == 'E')
                road.Cover(arm.Out - 1, RoadLength - 9f, RoadLength, 3f);

            arm.Baseline = new LinearSegment(new Node(), new Node());
            Place(arm);
            arm.Lines = new RoadLines(road, arm.Baseline);
            Junction.Add(road, RoadSide.End, arm.Lines.GetAngle(RoadSide.End));
        }

        private static void Place(ArmView arm)
        {
            var (sine, cosine) = MathF.SinCos(arm.Angle * MathF.PI / 180f);
            var outward = new Vector2(cosine, sine);
            // From the middle of the road to its center line, toward the lanes that come in.
            var side = new Vector2(-outward.Y, outward.X) * (arm.Out - arm.In) * LaneWidth / 2f;
            (((Node)arm.Baseline.From).Position, ((Node)arm.Baseline.To).Position) = (
                side + outward * (arm.Distance + RoadLength), side + outward * arm.Distance);
        }

        // Edit --------------------
        protected override void TurnBaseline(Node end, Vector2 position)
        {
            if (position.Length() < 1f) return;

            var arm = _arms.First(arm => arm.Baseline.From == end);
            var others = _arms.Where(other => other != arm).ToArray();
            var after = others.Min(other => Modulo(other.Angle - arm.Angle) - GetLeastGap(arm, other));
            var before = others.Min(other => Modulo(arm.Angle - other.Angle) - GetLeastGap(arm, other));
            var turn = Modulo(MathF.Atan2(position.Y, position.X) * 180f / MathF.PI - arm.Angle + 180f) - 180f;

            arm.Angle = Modulo(arm.Angle + Math.Clamp(turn, Math.Min(-before, 0f), Math.Max(after, 0f)));
            Place(arm);
        }

        // The outer lines of two roads have to meet before both roads end.
        private static float GetLeastGap(ArmView arm, ArmView other)
        {
            for (int angle = 20; angle < 120; angle++)
            {
                var (sine, cosine) = MathF.SinCos(angle * MathF.PI / 180f);
                if ((other.Half + arm.Half * cosine) / sine <= arm.Distance - LeastRoom
                    && (arm.Half + other.Half * cosine) / sine <= other.Distance - LeastRoom) return angle;
            }

            return 120f;
        }

        private static float Modulo(float angle) => (angle % 360f + 360f) % 360f;

        // Lifetime --------------------
        public override void Dispose()
        {
            foreach (var arm in _arms)
            {
                arm.Lines.Dispose();
                var ends = new[] { (Node)arm.Baseline.From, (Node)arm.Baseline.To };
                arm.Baseline.Dispose();
                foreach (var node in ends) node.Dispose();
            }
            Model.Dispose();
        }
    }
}
