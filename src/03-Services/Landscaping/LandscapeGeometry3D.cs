using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Landscaping
{
    public class LandscapeGeometry3D : ILandscapeGeometry<Vector3>
    {
        public void Validate(Vector3 point)
        {
            if (!UniMath.IsFinite(point)) throw new ArgumentOutOfRangeException(nameof(point));
        }

        public double Distance(Vector3 first, Vector3 second) => UniMath.Distance(first, second);
        public Vector3 Lerp(Vector3 first, Vector3 second, double amount) => UniMath.Lerp(first, second, amount);

        public bool TryGetDirection(Vector3 first, Vector3 second, out Vector3 direction)
        {
            direction = default;
            var length = Distance(first, second);
            if (length == 0) return false;

            direction = new Vector3(
                (float)(((double)second.X - first.X) / length),
                (float)(((double)second.Y - first.Y) / length),
                (float)(((double)second.Z - first.Z) / length));

            return true;
        }

        public bool TryCreatePolygon(IReadOnlyList<Vector3> points, out LandscapePolygon<Vector3> polygon)
        {
            if (points == null) throw new ArgumentNullException(nameof(points));
            polygon = null;
            foreach (var point in points) Validate(point);
            if (points.Count < 3) return false;

            // Build an orthonormal basis in double precision, independent of the world axes.
            var origin = points[0];
            var farthest = 0;
            var extent = 0d;
            for (var index = 1; index < points.Count; index++)
            {
                var distance = Distance(origin, points[index]);
                if (distance <= extent) continue;
                farthest = index;
                extent = distance;
            }

            if (extent == 0) return false;
            var ux = ((double)points[farthest].X - origin.X) / extent;
            var uy = ((double)points[farthest].Y - origin.Y) / extent;
            var uz = ((double)points[farthest].Z - origin.Z) / extent;
            var nx = 0d;
            var ny = 0d;
            var nz = 0d;
            var normalLength = 0d;
            foreach (var point in points)
            {
                var x = (double)point.X - origin.X;
                var y = (double)point.Y - origin.Y;
                var z = (double)point.Z - origin.Z;
                var cx = uy * z - uz * y;
                var cy = uz * x - ux * z;
                var cz = ux * y - uy * x;
                var length = Math.Sqrt(cx * cx + cy * cy + cz * cz);
                if (length <= normalLength) continue;
                normalLength = length;
                nx = cx;
                ny = cy;
                nz = cz;
            }

            if (normalLength <= extent * 1e-10) return false;
            nx /= normalLength;
            ny /= normalLength;
            nz /= normalLength;
            var vx = ny * uz - nz * uy;
            var vy = nz * ux - nx * uz;
            var vz = nx * uy - ny * ux;
            var projected = new PlanarTriangulator.Point[points.Count];
            for (var index = 0; index < points.Count; index++)
            {
                var x = (double)points[index].X - origin.X;
                var y = (double)points[index].Y - origin.Y;
                var z = (double)points[index].Z - origin.Z;
                if (Math.Abs(x * nx + y * ny + z * nz) > UniMath.Epsilon * extent) return false;
                projected[index] = new PlanarTriangulator.Point(x * ux + y * uy + z * uz, x * vx + y * vy + z * vz);
            }

            if (!PlanarTriangulator.TryCreate(projected, out var triangles)) return false;
            polygon = new TriangulatedLandscapePolygon<Vector3>(points, triangles, this);
            return true;
        }
    }
}
