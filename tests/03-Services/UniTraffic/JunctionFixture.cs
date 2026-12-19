using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Tests
{
    // The junctions of the seven pictures that they were drawn with.
    internal static class JunctionFixture
    {
        public const float RoadLength = 30f;
        public const float LaneWidth = 3f;

        // The roads by the letters of their names, and the number of lanes into the junction and out of it.
        public static readonly IReadOnlyDictionary<string, (char Name, float Angle, int In, int Out)[]> Pictures =
            new Dictionary<string, (char, float, int, int)[]>
            {
                ["Wide"] = new[] { ('W', 180f, 2, 2), ('N', 90f, 2, 2), ('E', 0f, 2, 2), ('S', 270f, 2, 2) },
                ["Crossing"] = new[] { ('W', 180f, 2, 2), ('N', 90f, 1, 1), ('E', 0f, 2, 2), ('S', 270f, 1, 1) },
                ["Uneven"] = new[] { ('W', 180f, 2, 1), ('N', 90f, 1, 1), ('E', 0f, 2, 1), ('S', 270f, 1, 1) },
                ["ThreeWay"] = new[] { ('W', 180f, 2, 2), ('N', 90f, 1, 1), ('E', 0f, 2, 2) },
                ["Through"] = new[] { ('W', 180f, 2, 2), ('N', 90f, 1, 1), ('E', 0f, 2, 2) },
                // The north road is A, and the other ones follow clockwise: B, C and D.
                ["FiveWay"] = new[]
                {
                    ('W', 180f, 1, 1), ('A', 108f, 2, 1), ('B', 36f, 3, 2), ('C', -36f, 2, 2), ('D', 252f, 2, 2),
                },
                // A zone covers the inner lane that leaves to the east.
                ["Zone"] = new[] { ('W', 180f, 2, 2), ('N', 90f, 1, 1), ('E', 0f, 2, 2), ('S', 270f, 1, 1) },
            };


        public static Road CreateRoad(int inbound, int outbound, bool isReversed) =>
            isReversed ? CreateReversedRoad(inbound, outbound) : CreateRoad(inbound, outbound);

        // A road that ends at the junction, with the lanes out of it on the left.
        public static Road CreateRoad(int inbound, int outbound) => new(
            RoadLength, LaneWidth, inbound > 0 ? new Pivot(outbound) : new Pivot(outbound - 1, 1f),
            Enumerable.Repeat(LaneDirection.Backward, outbound)
                .Concat(Enumerable.Repeat(LaneDirection.Forward, inbound)).ToArray());

        // The same road the other way around, which starts at the junction.
        public static Road CreateReversedRoad(int inbound, int outbound) => new(
            RoadLength, LaneWidth, outbound > 0 ? new Pivot(inbound) : new Pivot(inbound - 1, 1f),
            Enumerable.Repeat(LaneDirection.Backward, inbound)
                .Concat(Enumerable.Repeat(LaneDirection.Forward, outbound)).ToArray());

        // Covers the inner lane that leaves the junction, as far as the junction.
        public static void CoverInner(Road road, int inbound, int outbound, bool isReversed)
        {
            if (isReversed) road.Cover(inbound, 0f, 12f, 4f);
            else road.Cover(outbound - 1, RoadLength - 12f, RoadLength, 4f);
        }

        public static Junction CreateJunction(string picture, out Dictionary<char, Arm> arms, bool isReversed = false)
        {
            var junction = new Junction();
            arms = new Dictionary<char, Arm>();

            foreach (var (name, angle, inbound, outbound) in Pictures[picture])
            {
                var road = CreateRoad(inbound, outbound, isReversed);
                if (picture == "Zone" && name == 'E') CoverInner(road, inbound, outbound, isReversed);
                arms.Add(name, junction.Add(road, isReversed ? RoadSide.Start : RoadSide.End, angle));
            }

            if (picture == "Through") junction.Through = (arms['W'], arms['E']);
            junction.ConnectLanes();
            return junction;
        }

        // Every link as the road and the lane that it comes from and goes to. The lanes count from the right.
        public static string[] Describe(Junction junction, Dictionary<char, Arm> arms) => junction.Links.Select(link =>
        {
            return $"{Name(link.FromArm, link.FromArm.Inbound, link.From)}"
                + $"{Name(link.ToArm, link.ToArm.Outbound, link.To)}";

            string Name(Arm arm, IReadOnlyList<Piece> lanes, Piece lane) =>
                $"{arms.Single(each => each.Value == arm).Key}{lanes.ToList().IndexOf(lane)}";
        }).ToArray();
    }
}
