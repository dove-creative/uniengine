using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // The ground between two ways that part from one place, as long as they are near to each other or up to a line that
    // closes it. It is hatched, and has a line on both sides.
    internal static class Gore
    {
        // Internal
        // How wide it gets, in widths of a lane.
        public const float WidthInLanes = 2f / 3f;
        private const float WidthTolerance = 0.0001f;
        private const float MinLength = 0.1f;


        // Content --------------------
        // Both ways lead away from the place, and the left one lies on the left. Beside them lie the lanes.
        public static void Draw(
            DesignSketch sketch, IReadOnlyList<Vector2> left, IReadOnlyList<Vector2> right, bool isSameWay,
            float laneWidth, IReadOnlyList<Vector2> end = null)
        {
            var feet = Find(left, right, foot => end == null
                ? Vector2.Distance(foot.Left, foot.Right) <= laneWidth * WidthInLanes : !IsCrossed(foot, end));
            if (feet.Count < 2 || feet[^1].Way < MinLength) return;

            // It lies on both sides a little, and hides the outer lines there.
            var sides = new[]
            {
                DesignPath.Create(feet.Select(foot => foot.Left - foot.Across * DesignSketch.Overlap).ToArray()),
                DesignPath.Create(feet.Select(foot => foot.Right + foot.Across * DesignSketch.Overlap).ToArray()),
            };
            var count = sketch.Areas.Count;
            DesignSketch.Enclose(sketch.Areas, (sides[0], true), (sides[1], false));
            sketch.Pavement.AddRange(sketch.Areas.Skip(count).ToArray());

            // The pattern goes on across from the left side.
            var (hatch, half) = (Band.GetHatch(isSameWay), DesignLine.DefaultWidth / 2f);
            var ways = new[]
            {
                DesignPath.Create(feet.Select(foot => new DesignPoint(foot.Left, new Vector2(0f, foot.Way)))),
                DesignPath.Create(feet.Select(foot => new DesignPoint(
                    foot.Right, new Vector2(Vector2.Distance(foot.Left, foot.Right), foot.Way)))),
            };
            sketch.AddHatching(hatch, ways[0], ways[1]);
            sketch.AddLine(Band.GetSolid(hatch), ways[0], -half);
            sketch.AddLine(Band.GetSolid(hatch), ways[1], half);
        }

        private readonly struct Foot
        {
            public readonly float Way;
            public readonly Vector2 Left;
            public readonly Vector2 Right;
            // From the left to the right, of length 1.
            public readonly Vector2 Across;

            public Foot(float way, Vector2 left, Vector2 right, Vector2 across) =>
                (Way, Left, Right, Across) = (way, left, right, across);
        }

        // Up to the last place that belongs to it.
        private static List<Foot> Find(
            IReadOnlyList<Vector2> left, IReadOnlyList<Vector2> right, Func<Foot, bool> isInside)
        {
            var feet = new List<Foot>();
            var way = 0f;
            for (int i = 1; i < left.Count; i++)
            {
                var (from, to) = (left[i - 1], left[i]);
                var length = Vector2.Distance(from, to);
                if (length <= DesignPath.MinGap) continue;
                var along = (to - from) / length;
                var across = new Vector2(along.Y, -along.X);
                if (feet.Count == 0) feet.Add(Look(0f));
                var count = Math.Max(1, (int)MathF.Ceiling(length / LaneWay.HingeGap));
                for (int step = 1; step <= count; step++)
                {
                    var last = length * (step - 1) / count;
                    var next = length * step / count;
                    if (isInside(Look(next)))
                    {
                        feet.Add(Look(next));
                        continue;
                    }

                    while (next - last > WidthTolerance)
                    {
                        var middle = (last + next) / 2f;
                        if (isInside(Look(middle))) last = middle;
                        else next = middle;
                    }
                    feet.Add(Look(last));
                    return feet;
                }
                way += length;
                // The right way can still go on where the left one ends.
                if (i < left.Count - 1) continue;
                foreach (var place in right.Skip(FindNearest(right, to).Leg))
                {
                    var foot = new Foot(way, to, place, across);
                    if (!isInside(foot)) break;
                    feet.Add(foot);
                }

                Foot Look(float distance)
                {
                    // Where the ways still lie on each other nothing is between them.
                    var place = from + along * distance;
                    var other = FindNearest(right, place).Place;
                    return new Foot(
                        way + distance, place, Vector2.Dot(other - place, across) > 0f ? other : place, across);
                }
            }

            return feet;
        }

        // Whether a line lies between both sides there.
        private static bool IsCrossed(Foot foot, IReadOnlyList<Vector2> line)
        {
            var way = foot.Right - foot.Left;
            for (int i = 1; i < line.Count; i++)
            {
                var (from, to) = (line[i - 1] - foot.Left, line[i] - foot.Left);
                if (Cross(way, from) > 0f == Cross(way, to) > 0f) continue;
                if (Cross(to - from, -from) > 0f != Cross(to - from, way - from) > 0f) return true;
            }

            return false;

            static float Cross(Vector2 one, Vector2 other) => one.X * other.Y - one.Y * other.X;
        }

        // With the number of the place that comes next on the way.
        private static (Vector2 Place, int Leg) FindNearest(IReadOnlyList<Vector2> way, Vector2 place)
        {
            var (nearest, leg, gap) = (way[0], 1, float.PositiveInfinity);
            for (int i = 1; i < way.Count; i++)
            {
                var (from, step) = (way[i - 1], way[i] - way[i - 1]);
                var rate = step == default ? 0f : Vector2.Dot(place - from, step) / step.LengthSquared();
                var each = from + step * Math.Clamp(rate, 0f, 1f);
                var distance = Vector2.DistanceSquared(each, place);
                if (distance < gap) (nearest, leg, gap) = (each, i, distance);
            }

            return (nearest, leg);
        }
    }
}
