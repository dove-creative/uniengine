using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Landscaping
{
    internal static class PlanarTriangulator
    {
        internal readonly struct Point
        {
            public readonly double X, Y;
            public Point(double x, double y) { X = x; Y = y; }
        }

        internal readonly struct Triangle
        {
            public readonly int A, B, C;
            public readonly double Area;
            public Triangle(int a, int b, int c, double area) { A = a; B = b; C = c; Area = area; }
        }

        private const double Tolerance = 1e-10;


        internal static bool TryCreate(Point[] input, out List<Triangle> triangles)
        {
            triangles = null;
            if (input.Length < 3) return false;
            var extent = 0d;
            foreach (var point in input)
                extent = Math.Max(extent, Math.Max(Math.Abs(point.X - input[0].X), Math.Abs(point.Y - input[0].Y)));
            if (extent == 0) return false;

            var points = new Point[input.Length];
            var indices = new List<int>();
            for (var index = 0; index < input.Length; index++)
            {
                points[index] = new Point(
                    (input[index].X - input[0].X) / extent,
                    (input[index].Y - input[0].Y) / extent);
                indices.Add(index);
            }

            if (Same(points[0], points[points.Length - 1])) indices.RemoveAt(indices.Count - 1);
            if (indices.Count < 3) return false;
            for (var first = 0; first < indices.Count; first++)
                for (var second = first + 1; second < indices.Count; second++)
                    if (Same(points[indices[first]], points[indices[second]])) return false;

            for (var first = 0; first < indices.Count; first++)
            {
                var firstNext = (first + 1) % indices.Count;
                for (var second = first + 1; second < indices.Count; second++)
                {
                    var secondNext = (second + 1) % indices.Count;
                    if (firstNext == second || secondNext == first) continue;
                    if (Intersects(points[indices[first]], points[indices[firstNext]],
                        points[indices[second]], points[indices[secondNext]])) return false;
                }
            }

            // Remove only a redundant point between its neighbours, not a backtracking edge.
            var changed = true;
            while (changed && indices.Count >= 3)
            {
                changed = false;
                for (var index = 0; index < indices.Count; index++)
                {
                    var a = points[indices[(index + indices.Count - 1) % indices.Count]];
                    var b = points[indices[index]];
                    var c = points[indices[(index + 1) % indices.Count]];
                    if (Math.Abs(Cross(a, b, c)) > Tolerance) continue;
                    if (!Between(a, c, b)) return false;
                    indices.RemoveAt(index);
                    changed = true;
                    break;
                }
            }

            if (indices.Count < 3) return false;
            var signedArea = 0d;
            for (var index = 0; index < indices.Count; index++)
            {
                var a = points[indices[index]];
                var b = points[indices[(index + 1) % indices.Count]];
                signedArea += a.X * b.Y - b.X * a.Y;
            }

            if (Math.Abs(signedArea) <= Tolerance) return false;
            if (signedArea < 0) indices.Reverse();
            var result = new List<Triangle>();
            while (indices.Count > 3)
            {
                var clipped = false;
                for (var index = 0; index < indices.Count; index++)
                {
                    var a = indices[(index + indices.Count - 1) % indices.Count];
                    var b = indices[index];
                    var c = indices[(index + 1) % indices.Count];
                    var area = Cross(points[a], points[b], points[c]);
                    if (area <= Tolerance) continue;
                    var occupied = false;
                    foreach (var other in indices)
                    {
                        if (other == a || other == b || other == c) continue;
                        if (Cross(points[a], points[b], points[other]) >= -Tolerance
                            && Cross(points[b], points[c], points[other]) >= -Tolerance
                            && Cross(points[c], points[a], points[other]) >= -Tolerance)
                        {
                            occupied = true;
                            break;
                        }
                    }

                    if (occupied) continue;
                    result.Add(new Triangle(a, b, c, area * extent * extent / 2));
                    indices.RemoveAt(index);
                    clipped = true;
                    break;
                }

                if (!clipped) return false;
            }

            var lastArea = Cross(points[indices[0]], points[indices[1]], points[indices[2]]) * extent * extent / 2;
            if (lastArea <= 0) return false;
            result.Add(new Triangle(indices[0], indices[1], indices[2], lastArea));
            triangles = result;
            return true;
        }

        private static double Cross(Point a, Point b, Point c) =>
            (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        private static bool Same(Point a, Point b) =>
            Math.Abs(a.X - b.X) <= Tolerance && Math.Abs(a.Y - b.Y) <= Tolerance;
        private static bool Between(Point a, Point b, Point p) =>
            p.X >= Math.Min(a.X, b.X) - Tolerance && p.X <= Math.Max(a.X, b.X) + Tolerance
            && p.Y >= Math.Min(a.Y, b.Y) - Tolerance && p.Y <= Math.Max(a.Y, b.Y) + Tolerance;

        private static bool Intersects(Point a, Point b, Point c, Point d)
        {
            var abC = Cross(a, b, c);
            var abD = Cross(a, b, d);
            var cdA = Cross(c, d, a);
            var cdB = Cross(c, d, b);
            if (Math.Abs(abC) <= Tolerance && Between(a, b, c)) return true;
            if (Math.Abs(abD) <= Tolerance && Between(a, b, d)) return true;
            if (Math.Abs(cdA) <= Tolerance && Between(c, d, a)) return true;
            if (Math.Abs(cdB) <= Tolerance && Between(c, d, b)) return true;
            return abC * abD < 0 && cdA * cdB < 0;
        }
    }
}
