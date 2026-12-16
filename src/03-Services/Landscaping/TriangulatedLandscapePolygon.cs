using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Landscaping
{
    internal class TriangulatedLandscapePolygon<P> : LandscapePolygon<P>
    {
        public override double Area { get; }
        private readonly P[] _points;
        private readonly List<PlanarTriangulator.Triangle> _triangles;
        private readonly ILandscapeGeometry<P> _geometry;


        public TriangulatedLandscapePolygon(
            IReadOnlyList<P> points,
            List<PlanarTriangulator.Triangle> triangles,
            ILandscapeGeometry<P> geometry)
        {
            _points = new P[points.Count];
            for (var index = 0; index < points.Count; index++) _points[index] = points[index];
            _triangles = triangles;
            _geometry = geometry;
            foreach (var triangle in triangles) Area += triangle.Area;
        }

        public override P Sample(double triangle, double first, double second)
        {
            if (!(triangle >= 0 && triangle < 1 && first >= 0 && first < 1 && second >= 0 && second < 1))
                throw new ArgumentOutOfRangeException(nameof(triangle), "Sample values must be in [0, 1).");
            var distance = triangle * Area;
            var chosen = _triangles[_triangles.Count - 1];
            foreach (var item in _triangles)
            {
                if (distance < item.Area) { chosen = item; break; }
                distance -= item.Area;
            }

            var edge = _geometry.Lerp(_points[chosen.B], _points[chosen.C], second);
            return _geometry.Lerp(_points[chosen.A], edge, Math.Sqrt(first));
        }
    }
}
