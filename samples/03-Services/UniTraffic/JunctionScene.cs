using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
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
        Gap,
    }

    // Straight Avenues around the middle of a Junction. Each one turns around the middle by its outer end, as far as
    // its neighbors leave room.
    internal class JunctionScene : DemoScene
    {
        // Front --------------------
        public override Vector2 Size => new(2f * (_arms.Max(arm => arm.Distance) + RoadLength) + 6f);
        public JunctionKind Kind { get; }
        public Junction Junction { get; } = new();

        // Roads
        // The outer ends.
        public override IReadOnlyList<Node> Nodes => _arms.Select(arm => (Node)arm.Avenue.Spine.Line.From).ToArray();
        // Those through the Junction, by the road that each one comes from.
        public override IReadOnlyList<(char Group, Lane Lane)> Lanes => Junction.Lanes.Select(lane => (
            _arms.First(arm => arm.End.Inbound.Any(each => each.End == lane.Start)).Name, lane)).ToArray();

        // Internal
        // A dashed line comes back every 6 m, so it ends with a gap before the junction.
        private const float RoadLength = 18f;
        // Between the corners of two neighbors.
        private const float LeastRoom = 1f;
        private readonly Arm[] _arms;

        // An Avenue that ends at the Junction.
        private class Arm
        {
            public char Name;
            // Where it lies, seen from the middle, in degrees.
            public float Angle;
            // From the middle to its end.
            public float Distance;
            public int In;
            public int Out;
            public Avenue Avenue;
            public AvenueEnd End => Avenue.GetEnd(SpineSide.End);
            public float Half => (In + Out) * LaneWidth / 2f + Shoulder;
        }


        // Content --------------------
        // Construction
        public JunctionScene(JunctionKind kind)
        {
            Kind = kind;
            _arms = CreateArms(kind);
            foreach (var arm in _arms) AddRoad(arm);

            // Nobody stops in the middle of a road that goes on, so it has no box.
            if (kind == JunctionKind.Through) Junction.Through = (_arms[0].End, _arms[2].End);
            else Junction.HasBox = true;
            Junction.ConnectLanes(_arms.Select(arm => arm.End).ToArray());
            foreach (var guide in GetGuides(kind)) Junction.AddGuide(FindInnermost(guide[0], guide[1]));
            Designs.Add(Junction);
            Refresh();
        }

        // The lane from one road to another that lies farthest to the left for its drivers.
        private Lane FindInnermost(char from, char to)
        {
            var (inbound, outbound) = (Find(from).Inbound, Find(to).Outbound);
            return inbound.SelectMany(lane => lane.Next).Last(lane => outbound.Any(each => each.Start == lane.End));

            AvenueEnd Find(char name) => _arms.First(arm => arm.Name == name).End;
        }

        // The number of lanes into the junction and out of it.
        private static Arm[] CreateArms(JunctionKind kind) => kind switch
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

        private static Arm Create(char name, float angle, float distance, int inbound, int outbound) => new()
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
            JunctionKind.Gap => new[] { "WN", "WE", "SE" },
            _ => new[] { "WN", "ES" },
        };

        // The Spine is the center line, and the lanes out of the Junction lie on its left.
        private void AddRoad(Arm arm)
        {
            var line = new Segment(new Node(new Vector2(RoadLength, 0f)), new Node());
            arm.Avenue = Add(new Avenue(line));
            for (int i = arm.Out - 1; i >= 0; i--) arm.Avenue.AddLane(Backward, -(i + 0.5f) * LaneWidth, LaneWidth);
            for (int i = 0; i < arm.In; i++) arm.Avenue.AddLane(Forward, (i + 0.5f) * LaneWidth, LaneWidth);

            // The inner lane that leaves only starts farther away.
            if (Kind == JunctionKind.Gap && arm.Name == 'E')
            {
                var inner = arm.Avenue.Lanes[arm.Out - 1];
                arm.Avenue.Split(inner, RoadLength - 8f);
                arm.Avenue.RemoveLane(inner);
            }

            Place(arm);
        }

        private static void Place(Arm arm)
        {
            var (sine, cosine) = MathF.SinCos(arm.Angle * MathF.PI / 180f);
            var outward = new Vector2(cosine, sine);
            // From the middle of the road to its center line, toward the lanes that come in.
            var side = new Vector2(-outward.Y, outward.X) * (arm.Out - arm.In) * LaneWidth / 2f;
            var line = arm.Avenue.Spine.Line;
            (((Node)line.From).Position, ((Node)line.To).Position) = (
                side + outward * (arm.Distance + RoadLength), side + outward * arm.Distance);
        }

        // Edit --------------------
        protected override void Move(Node end, Vector2 position)
        {
            if (position.Length() < 1f) return;

            var arm = _arms.First(arm => arm.Avenue.Spine.Line.From == end);
            var others = _arms.Where(other => other != arm).ToArray();
            var after = others.Min(other => Modulo(other.Angle - arm.Angle) - GetLeastGap(arm, other));
            var before = others.Min(other => Modulo(arm.Angle - other.Angle) - GetLeastGap(arm, other));
            var turn = Modulo(MathF.Atan2(position.Y, position.X) * 180f / MathF.PI - arm.Angle + 180f) - 180f;

            arm.Angle = Modulo(arm.Angle + Math.Clamp(turn, Math.Min(-before, 0f), Math.Max(after, 0f)));
            Place(arm);
        }

        // The outer lines of two roads have to meet before both roads end.
        private static float GetLeastGap(Arm arm, Arm other)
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
            Junction.Dispose();
            base.Dispose();
        }
    }
}
