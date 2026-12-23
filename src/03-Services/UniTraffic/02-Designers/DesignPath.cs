using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using IReadOnlySegment = BlackThunder.GeoSystem.Geometry.Planar.IReadOnlySegment;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A way on the ground, which also knows where the pattern of what is painted along it lies. The pattern does not
    /// depend on how the ground is divided, so it goes on over every cut.
    /// </summary>
    public class DesignPath
    {
        // Front
        public IReadOnlySegment Segment => _segment;
        /// <summary>
        /// The place in the pattern at each hinge of the Segment. Y is the distance along the Spine and X the one
        /// across. In a Junction, which has no Spine, Y starts with 0.
        /// </summary>
        public IReadOnlyList<Vector2> Pattern { get; }

        // Internal
        // Nearer to each other two points are the same one.
        internal const float MinGap = 0.001f;
        private readonly Segment _segment;

        // Goes through the points that it was made with.
        private class PointShaper : Shaper
        {
            protected override int RequiredHandleCount => 0;
            private readonly IReadOnlyList<DesignPoint> _points;


            public PointShaper(IReadOnlyList<DesignPoint> points) => _points = points;

            protected override bool TryCreatePositions(
                Vector2 from,
                Vector2 to,
                IReadOnlyList<Vector2> handles,
                float targetLength,
                List<Vector2> positions)
            {
                positions.AddRange(_points.Skip(1).Select(point => point.Position));
                return true;
            }
        }


        // Content --------------------
        // Construction
        private DesignPath(IReadOnlyList<DesignPoint> points)
        {
            Pattern = points.Select(point => point.Pattern).ToArray();
            _segment = new Segment(
                new Node(points[0].Position),
                new Node(points[points.Count - 1].Position),
                points.Count == 2 ? null : new PointShaper(points).CreateEntry());
        }

        // Null for a way without a length.
        internal static DesignPath Create(IEnumerable<DesignPoint> points)
        {
            var way = new List<DesignPoint>();
            DesignPoint? last = null;

            foreach (var point in points)
            {
                last = point;
                if (way.Count == 0 || !IsSame(way[way.Count - 1], point)) way.Add(point);
            }

            // It ends exactly where the last point lies.
            if (last is not { } end) return null;
            while (way.Count > 1 && IsSame(way[way.Count - 1], end)) way.RemoveAt(way.Count - 1);
            if (way.Count == 1 && IsSame(way[0], end)) return null;
            way.Add(end);

            return new DesignPath(way);

            static bool IsSame(DesignPoint one, DesignPoint other) =>
                Vector2.Distance(one.Position, other.Position) < MinGap;
        }

        // Its pattern starts at its own start.
        internal static DesignPath Create(IReadOnlyList<Vector2> positions)
        {
            var along = 0f;
            return Create(positions.Select((position, i) =>
            {
                if (i > 0) along += Vector2.Distance(positions[i - 1], position);
                return new DesignPoint(position, new Vector2(0f, along));
            }));
        }

        // Points --------------------
        // Everything between two distances along the segment.
        internal IEnumerable<DesignPoint> GetPoints(float from, float to)
        {
            var hinges = _segment.Hinges;
            yield return GetPoint(from);
            for (int i = 0; i < hinges.Count; i++)
                if (hinges[i].Distance > from + MinGap && hinges[i].Distance < to - MinGap)
                    yield return new DesignPoint(hinges[i].Position, Pattern[i]);
            yield return GetPoint(to);
        }

        internal IEnumerable<DesignPoint> GetPoints() =>
            _segment.Hinges.Select((hinge, i) => new DesignPoint(hinge.Position, Pattern[i]));

        private DesignPoint GetPoint(float distance)
        {
            var hinges = _segment.Hinges;
            var next = 1;
            while (next < hinges.Count - 1 && hinges[next].Distance < distance) next++;
            var (from, to) = (hinges[next - 1], hinges[next]);

            return DesignPoint.Lerp(
                new DesignPoint(from.Position, Pattern[next - 1]),
                new DesignPoint(to.Position, Pattern[next]),
                Math.Clamp((distance - from.Distance) / (to.Distance - from.Distance), 0f, 1f));
        }
    }
}
