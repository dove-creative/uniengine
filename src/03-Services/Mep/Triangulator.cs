using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // Cuts ears off a polygon until one triangle is left, so concave Polys are split correctly.
    internal static class Triangulator
    {
        private const float Tolerance = 1e-7f;


        public static bool TrySplit(Poly poly, List<Face> faces)
        {
            var normal = poly.Normal;
            var rest = poly.Vertices.ToList();
            if (normal == Vector3.Zero || IsCrossed()) return false;

            var start = faces.Count;

            while (rest.Count > 3)
            {
                // A corner on a straight line is cut only when nothing else is left.
                if (TryCut(Tolerance) || TryCut(-Tolerance)) continue;

                faces.RemoveRange(start, faces.Count - start);
                return false;
            }

            faces.Add(new Face(rest[0], rest[1], rest[2]));
            return true;

            bool IsCrossed()
            {
                var count = rest.Count;

                for (int i = 0; i < count - 2; i++)
                {
                    // The last side and the first one are neighbors, which can only touch.
                    for (int j = i + 2; j < (i == 0 ? count - 1 : count); j++)
                    {
                        var (a, b, c, d) = (rest[i], rest[i + 1], rest[j], rest[(j + 1) % count]);
                        if (IsBetween(a, b, c, d) && IsBetween(c, d, a, b)) return true;
                    }
                }

                return false;
            }

            // Whether the line through a and b passes between the other two.
            bool IsBetween(Vertex a, Vertex b, Vertex c, Vertex d)
            {
                var (first, second) = (Turn(a, b, c), Turn(a, b, d));
                return MathF.Min(first, second) < -Tolerance && MathF.Max(first, second) > Tolerance;
            }

            bool TryCut(float minimum)
            {
                for (int i = 0; i < rest.Count; i++)
                {
                    var a = rest[(i + rest.Count - 1) % rest.Count];
                    var b = rest[i];
                    var c = rest[(i + 1) % rest.Count];
                    if (Turn(a, b, c) <= minimum) continue;
                    if (rest.Any(p => p != a && p != b && p != c && IsInside(p, a, b, c))) continue;

                    faces.Add(new Face(a, b, c));
                    rest.RemoveAt(i);
                    return true;
                }

                return false;
            }

            bool IsInside(Vertex p, Vertex a, Vertex b, Vertex c) =>
                Turn(a, b, p) > -Tolerance && Turn(b, c, p) > -Tolerance && Turn(c, a, p) > -Tolerance;

            float Turn(Vertex a, Vertex b, Vertex c) =>
                Vector3.Dot(Vector3.Cross(b.Position - a.Position, c.Position - b.Position), normal);
        }
    }
}
