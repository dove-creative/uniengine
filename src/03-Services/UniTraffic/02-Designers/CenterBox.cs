using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Corner = BlackThunder.UniTraffic.JunctionDesigner.Corner;

namespace BlackThunder.UniTraffic
{
    // The white line around the middle of a Junction. Its corners are where the outer lines of neighboring Avenues
    // would meet. Beside one that passes on one side, it ends at the outer line there.
    internal static class CenterBox
    {
        // Internal
        // The sine of the widest turn that an outer line makes when it only passes, which is 30 degrees.
        private const float PassingSine = 0.5f;


        // Content --------------------
        // It starts in the middle of a side, where its ends meet without a gap. There is none when the outer lines do
        // not go around a middle.
        public static DesignLine Create(IEnumerable<Corner> corners)
        {
            // Between the branches of one road there is no side of the box.
            var places = FindPlaces(corners.Where(corner => !corner.IsBetweenBranches).ToArray());
            if (places == null) return null;

            var middle = (places[places.Length - 1] + places[0]) / 2f;
            return DesignLine.Create(RoadMaterial.White, places.Prepend(middle).Append(middle).ToArray());
        }

        private static Vector2[] FindPlaces(IReadOnlyList<Corner> corners)
        {
            var count = corners.Count;
            var meetings = corners.Select(FindMeeting).ToArray();
            if (count < 3) return null;
            var places = new Vector2[count * 2];

            for (int i = 0; i < count; i++)
            {
                if (meetings[i] is { } meeting)
                {
                    places[2 * i] = places[2 * i + 1] = meeting;
                    continue;
                }

                // Straight over from the corners on both sides.
                if (corners[i].Outer == null
                    || meetings[(i + count - 1) % count] is not { } before
                    || meetings[(i + 1) % count] is not { } after) return null;
                places[2 * i] = GetNearest(corners[i], before);
                places[2 * i + 1] = GetNearest(corners[i], after);
            }

            return places;
        }

        private static Vector2? FindMeeting(Corner corner)
        {
            if (corner.Meeting is not { } meeting) return null;

            var (from, to) = (corner.Outer[0], corner.Outer[corner.Outer.Count - 1]);
            var (before, after) = (Vector2.Normalize(meeting - from), Vector2.Normalize(to - meeting));
            var isPassing = Vector2.Dot(before, after) > 0f
                && Math.Abs(before.X * after.Y - before.Y * after.X) <= PassingSine;
            return isPassing ? null : meeting;
        }

        private static Vector2 GetNearest(Corner corner, Vector2 position) =>
            corner.Outer.Zip(corner.Outer.Skip(1), (from, to) =>
            {
                var way = to - from;
                var rate = Vector2.Dot(position - from, way) / way.LengthSquared();
                return from + way * Math.Clamp(rate, 0f, 1f);
            }).OrderBy(place => Vector2.DistanceSquared(place, position)).First();
    }
}
