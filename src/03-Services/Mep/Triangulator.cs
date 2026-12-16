using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // Cuts ears off an outline until one triangle is left, so concave outlines are filled correctly.
    internal static class Triangulator
    {
        private const float Tolerance = 1e-7f;


        // Two triangles will share a side inside the outline, so a side is used only when it is free.
        public static bool TrySplit(
            IReadOnlyList<Vector3> outline, Func<int, int, bool> isFree, out List<(int A, int B, int C)> triangles)
        {
            triangles = new List<(int, int, int)>();
            var normal = GetNormal();
            var rest = Enumerable.Range(0, outline.Count).ToList();
            if (normal == Vector3.Zero || IsCrossed()) return false;

            while (rest.Count > 3)
            {
                // A corner on a straight line is cut only when nothing else is left.
                if (!TryCut(Tolerance, triangles) && !TryCut(-Tolerance, triangles)) return false;
            }

            triangles.Add((rest[0], rest[1], rest[2]));
            return true;

            Vector3 GetNormal()
            {
                var sum = Vector3.Zero;
                for (int i = 1; i < outline.Count - 1; i++)
                    sum += Vector3.Cross(outline[i] - outline[0], outline[i + 1] - outline[0]);

                return sum.LengthSquared() > 1e-16f ? Vector3.Normalize(sum) : Vector3.Zero;
            }

            bool IsCrossed()
            {
                var count = rest.Count;

                for (int i = 0; i < count - 2; i++)
                {
                    // The last side and the first one are neighbors, which can only touch.
                    for (int j = i + 2; j < (i == 0 ? count - 1 : count); j++)
                    {
                        var (a, b, c, d) = (i, i + 1, j, (j + 1) % count);
                        if (IsBetween(a, b, c, d) && IsBetween(c, d, a, b)) return true;
                    }
                }

                return false;
            }

            // Whether the line through a and b passes between the other two.
            bool IsBetween(int a, int b, int c, int d)
            {
                var (first, second) = (Turn(a, b, c), Turn(a, b, d));
                return MathF.Min(first, second) < -Tolerance && MathF.Max(first, second) > Tolerance;
            }

            // The shortest cut is the best one, since thin triangles turn over early when a point is moved.
            bool TryCut(float minimum, List<(int, int, int)> result)
            {
                var (found, shortest) = (-1, float.PositiveInfinity);

                for (int i = 0; i < rest.Count; i++)
                {
                    var (a, b, c) = GetCorner(i);
                    var length = Vector3.DistanceSquared(outline[a], outline[c]);
                    if (length >= shortest || Turn(a, b, c) <= minimum || !isFree(a, c)) continue;
                    if (rest.Any(p => p != a && p != b && p != c && IsInside(p, a, b, c))) continue;

                    (found, shortest) = (i, length);
                }

                if (found < 0) return false;

                result.Add(GetCorner(found));
                rest.RemoveAt(found);

                return true;
            }

            (int, int, int) GetCorner(int i) =>
                (rest[(i + rest.Count - 1) % rest.Count], rest[i], rest[(i + 1) % rest.Count]);

            bool IsInside(int p, int a, int b, int c) =>
                Turn(a, b, p) > -Tolerance && Turn(b, c, p) > -Tolerance && Turn(c, a, p) > -Tolerance;

            float Turn(int a, int b, int c) =>
                Vector3.Dot(Vector3.Cross(outline[b] - outline[a], outline[c] - outline[b]), normal);
        }
    }
}
