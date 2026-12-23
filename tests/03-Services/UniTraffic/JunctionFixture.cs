using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    // The junctions of the seven pictures that they were drawn with.
    internal static class JunctionFixture
    {
        public const float RoadLength = 30f;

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
                // The inner lane that leaves to the east only starts behind a hatching.
                ["Zone"] = new[] { ('W', 180f, 2, 2), ('N', 90f, 1, 1), ('E', 0f, 2, 2), ('S', 270f, 1, 1) },
            };


        // Where a road comes to the junction, with its lanes as they are seen from the middle. Offsets count from the
        // middle of the road to the left.
        public class Place
        {
            public char Name;
            public float Angle;
            public float Distance = 12f;
            public int In;
            public int Out;
            public float Shoulder;
            // The inner lane that leaves does not reach the junction.
            public bool HasZone;
            // Its Spine starts at the junction.
            public bool IsReversed;
            public Vector2 Outward => new(MathF.Cos(Angle * MathF.PI / 180f), MathF.Sin(Angle * MathF.PI / 180f));
            public float Half => (In + Out) * W / 2f;
            // The center line, and the left side of the lanes out of the junction.
            public float Center => Out * W - Half;

            public Vector2 Get(float offset, float outward = 0f) =>
                Outward * (Distance + outward) + new Vector2(-Outward.Y, Outward.X) * offset;
            // Where a lane meets the junction, counted from the right for its drivers, and the line on its left.
            public Vector2 GetIn(int lane) => Get(Half - (lane + 0.5f) * W);
            public Vector2 GetOut(int lane) => Get((lane + 0.5f) * W - Half);
            public float GetInLeft(int lane) => Half - (lane + 1) * W;
            public float GetOutLeft(int lane) => (lane + 1) * W - Half;
        }

        public static IEnumerable<Place> GetPlaces(
            string picture, float distance = 12f, float shoulder = 0f, bool isReversed = false) =>
            Pictures[picture].Select(road => new Place
            {
                Name = road.Name,
                Angle = road.Angle,
                Distance = distance,
                In = road.In,
                Out = road.Out,
                Shoulder = shoulder,
                HasZone = picture == "Zone" && road.Name == 'E',
                IsReversed = isReversed,
            });

        // The Spine is the center line. The outer lanes come first.
        public static Avenue CreateRoad(Place place)
        {
            var (far, near) = (new Node(), new Node());
            var avenue = new Avenue(Arrange(place, near, far)) { Shoulder = place.Shoulder };

            foreach (var (count, isInbound) in new[] { (place.In, true), (place.Out, false) })
                for (int i = 0; i < count; i++)
                {
                    var isForward = isInbound != place.IsReversed;
                    var lane = avenue.AddLane(isForward ? F : B, (count - i - 0.5f) * (isForward ? W : -W), W);
                    if (isInbound || !place.HasZone || i < count - 1) continue;

                    // The stretch at the junction goes.
                    var rest = avenue.Split(lane, place.IsReversed ? 12f : RoadLength - 12f);
                    avenue.RemoveLane(lane == null || avenue.Spine.GetPlace(lane.Start).Along
                        == (place.IsReversed ? 0f : RoadLength) ? lane : rest);
                }

            return avenue;
        }

        private static Segment Arrange(Place place, Node near, Node far)
        {
            Move(place, near, far);
            return place.IsReversed ? new Segment(near, far) : new Segment(far, near);
        }

        // To the place where the road should be now.
        public static void Move(Place place, Avenue avenue)
        {
            var line = (Segment)avenue.Spine.Line;
            var (near, far) = place.IsReversed ? (line.From, line.To) : (line.To, line.From);
            Move(place, (Node)near, (Node)far);
        }

        // In one step, so that the length stays.
        private static void Move(Place place, Node near, Node far) =>
            (far.Position, near.Position) = (place.Get(place.Center, RoadLength), place.Get(place.Center));

        public static AvenueEnd GetEnd(Place place, Avenue avenue) =>
            avenue.GetEnd(place.IsReversed ? SpineSide.Start : SpineSide.End);

        public static Junction CreateJunction(
            IEnumerable<Place> places, out Dictionary<char, AvenueEnd> ends, (char From, char To)? through = null)
        {
            ends = places.ToDictionary(place => place.Name, place => GetEnd(place, CreateRoad(place)));
            var junction = new Junction();
            if (through is { } names) junction.Through = (ends[names.From], ends[names.To]);
            junction.ConnectLanes(ends.Values.ToArray());
            return junction;
        }

        public static Junction CreateJunction(
            string picture, out Dictionary<char, AvenueEnd> ends, bool isReversed = false) =>
            CreateJunction(
                GetPlaces(picture, isReversed: isReversed), out ends, picture == "Through" ? ('W', 'E') : null);

        // Every lane of the junction as the road and the lane that it comes from and goes to. The lanes count from the
        // right.
        public static (char From, int In, char To, int Out) Read(Lane lane, IReadOnlyDictionary<char, AvenueEnd> ends)
        {
            var (from, start) = Find(end => end.Inbound, each => each.End == lane.Start);
            var (to, end) = Find(end => end.Outbound, each => each.Start == lane.End);
            return (from, start, to, end);

            (char Name, int Index) Find(Func<AvenueEnd, IReadOnlyList<Lane>> getLanes, Func<Lane, bool> isThere) =>
                ends.SelectMany(end => getLanes(end.Value).Select((each, i) => (each, end.Key, i)))
                    .Where(each => isThere(each.each)).Select(each => (each.Key, each.i)).Single();
        }

        public static string[] Describe(Junction junction, IReadOnlyDictionary<char, AvenueEnd> ends) =>
            junction.Lanes.Select(lane => Read(lane, ends))
                .Select(each => $"{each.From}{each.In}{each.To}{each.Out}").ToArray();
    }
}
