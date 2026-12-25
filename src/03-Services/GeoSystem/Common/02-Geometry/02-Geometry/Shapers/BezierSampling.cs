using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    internal static class BezierSampling
    {
        // The rates are the parameters of the curve at the positions.
        public static bool TryCreate(
            Vector2[] controlPoints, float targetLength, List<Vector2> positions, List<double> rates = null)
        {
            var pending = new Stack<(Vector2[] Points, int Depth, double Start)>();
            pending.Push((controlPoints, 0, 0d));

            while (pending.Count != 0)
            {
                var (points, depth, start) = pending.Pop();
                double polygonLength = 0;

                for (int i = 1; i < points.Length; i++)
                    polygonLength += UniMath.Distance(points[i - 1], points[i]);

                // Every halving makes the part of the curve half as long.
                var middle = start + 0.5d / (1L << depth);
                if (polygonLength <= targetLength)
                {
                    if (positions.Count >= Shaper.MaximumPositionCount) return false;
                    positions.Add(points[^1]);
                    rates?.Add(2d * middle - start);
                    continue;
                }

                if (depth >= 32) return false;

                var (left, right) = Divide(points, 0.5d);
                pending.Push((right, depth + 1, middle));
                pending.Push((left, depth + 1, start));
            }

            return true;
        }

        /// <summary>
        /// Divides the curve at a distance along its positions. Both parts together are the same curve.
        /// </summary>
        public static bool TrySplit(
            Vector2[] controlPoints, float targetLength, float distance, out Vector2[] front, out Vector2[] back)
        {
            var positions = new List<Vector2> { controlPoints[0] };
            var rates = new List<double> { 0d };
            (front, back) = (null, null);
            if (!TryCreate(controlPoints, targetLength, positions, rates)) return false;

            var start = 0d;
            for (int i = 1; i < positions.Count; i++)
            {
                var length = UniMath.Distance(positions[i - 1], positions[i]);
                if (start + length < distance || length == 0d)
                {
                    start += length;
                    continue;
                }

                var rate = Math.Max(distance - start, 0d) / length;
                (front, back) = Divide(controlPoints, rates[i - 1] + (rates[i] - rates[i - 1]) * rate);
                return true;
            }

            return false;
        }

        // The way of de Casteljau: every level lies between the points of the one before.
        private static (Vector2[] Left, Vector2[] Right) Divide(Vector2[] points, double rate)
        {
            var left = new Vector2[points.Length];
            var right = new Vector2[points.Length];
            var work = points.ToArray();

            left[0] = points[0];
            right[^1] = points[^1];

            for (int level = 1; level < points.Length; level++)
            {
                for (int i = 0; i < points.Length - level; i++)
                    work[i] = UniMath.Lerp(work[i], work[i + 1], rate);
                left[level] = work[0];
                right[^(level + 1)] = work[^(level + 1)];
            }

            return (left, right);
        }
    }
}
