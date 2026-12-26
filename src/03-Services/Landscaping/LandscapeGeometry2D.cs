using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Landscaping
{
    public class LandscapeGeometry2D : ILandscapeGeometry<Vector2>
    {
        public void Validate(Vector2 point)
        {
            if (!UniMath.IsFinite(point)) throw new ArgumentOutOfRangeException(nameof(point));
        }

        public double Distance(Vector2 first, Vector2 second) => UniMath.Distance(first, second);
        public Vector2 Lerp(Vector2 first, Vector2 second, double amount) => UniMath.Lerp(first, second, amount);

        public bool TryGetDirection(Vector2 first, Vector2 second, out Vector2 direction)
        {
            direction = default;
            var length = Distance(first, second);
            if (length == 0) return false;

            direction = new Vector2(
                (float)(((double)second.X - first.X) / length),
                (float)(((double)second.Y - first.Y) / length));

            return true;
        }

        public bool TryCreatePolygon(IReadOnlyList<Vector2> points, out LandscapePolygon<Vector2> polygon)
        {
            if (points == null) throw new ArgumentNullException(nameof(points));
            var projected = new PlanarTriangulator.Point[points.Count];
            for (var index = 0; index < points.Count; index++)
            {
                Validate(points[index]);
                projected[index] = new PlanarTriangulator.Point(points[index].X, points[index].Y);
            }

            polygon = null;
            if (!PlanarTriangulator.TryCreate(projected, out var triangles)) return false;
            polygon = new TriangulatedLandscapePolygon<Vector2>(points, triangles, this);
            return true;
        }
    }
}
