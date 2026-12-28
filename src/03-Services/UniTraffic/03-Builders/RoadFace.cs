using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // Something that lies on the pavement, divided into triangles that go clockwise when they are seen from above.
    internal class RoadFace
    {
        // Front
        public RoadMaterial Material { get; }
        public IReadOnlyList<DesignPoint> Points { get; }
        // The corners of each triangle, as numbers of the Points.
        public IReadOnlyList<(int A, int B, int C)> Triangles { get; }
        // The smallest and the largest coordinates of the Points.
        public Vector2 Min { get; }
        public Vector2 Max { get; }

        // Internal
        // How far the corner of a bend may lie away, in widths of the line. The one of a sharper bend is cut off.
        private const float LongestCorner = 4f;
        // On the inside of a bend it can lie farther away.
        private const float LongestInnerCorner = 10f;


        // Content --------------------
        // Construction
        // Between two ways that go beside each other. The next triangle goes on along the one that is behind.
        private RoadFace(RoadMaterial material, IReadOnlyList<DesignPoint> left, IReadOnlyList<DesignPoint> right)
        {
            (Material, Points) = (material, left.Concat(right).ToArray());
            (Min, Max) = (new Vector2(float.PositiveInfinity), new Vector2(float.NegativeInfinity));
            foreach (var point in Points)
                (Min, Max) = (Vector2.Min(Min, point.Position), Vector2.Max(Max, point.Position));
            var triangles = new List<(int, int, int)>();
            var (one, other) = (0, 0);

            while (one < left.Count - 1 || other < right.Count - 1)
            {
                var isLeft = other == right.Count - 1 || one < left.Count - 1
                    && (left.Count == right.Count ? one <= other : GetRate(left, one + 1) <= GetRate(right, other + 1));
                triangles.Add(isLeft
                    ? (one, one + 1, left.Count + other) : (one, left.Count + other + 1, left.Count + other));
                if (isLeft) one++;
                else other++;
            }

            Triangles = triangles;

            // How much of the way along the pattern lies behind a point.
            static float GetRate(IReadOnlyList<DesignPoint> way, int index)
            {
                var (from, to) = (way[0].Pattern.Y, way[way.Count - 1].Pattern.Y);
                return (way[index].Pattern.Y - from) / (to - from);
            }
        }

        public static RoadFace Create(DesignHatching hatching) => new(
            hatching.Material, hatching.Left.GetPoints().ToArray(), hatching.Right.GetPoints().ToArray());

        // The whole width of a line, between two distances along its way.
        public static RoadFace Create(DesignLine line, float from, float to)
        {
            var points = line.Path.GetPoints(from, to).ToArray();
            var isClosed = points.Length > 3
                && Vector2.Distance(points[0].Position, points[^1].Position) < DesignPath.MinGap;

            return new RoadFace(line.Material,
                CreateSide(points, line.Middle - line.Width / 2f, 0f, isClosed),
                CreateSide(points, line.Middle + line.Width / 2f, line.Width, isClosed));
        }

        // Paint --------------------
        private static DesignPoint[] CreateSide(DesignPoint[] points, float side, float across, bool isClosed) =>
            points.SelectMany((point, i) => GetRights(points, i, side, isClosed).Select(right =>
                new DesignPoint(point.Position + right * side, new Vector2(across, point.Pattern.Y)))).ToArray();

        // At a bend it leads to where the right sides before and behind it meet. A sharp bend has two such ways, which
        // only are the same on its inside.
        private static IEnumerable<Vector2> GetRights(DesignPoint[] points, int index, float side, bool isClosed)
        {
            var last = points.Length - 2;
            var (before, after) = (GetRightOf(index > 0 ? index - 1 : isClosed ? last : 0),
                GetRightOf(index <= last ? index : isClosed ? 0 : last));
            var middle = (before + after) / 2f;
            var length = middle.Length();
            if (length >= 1f / LongestCorner) return new[] { middle / (length * length) };

            var isInside = (before.X * after.Y - before.Y * after.X) * side < 0f;
            if (!isInside || length == 0f) return new[] { before, after };
            var corner = middle / length * Math.Min(1f / length, LongestInnerCorner);
            return new[] { corner, corner };

            Vector2 GetRightOf(int leg)
            {
                var way = Vector2.Normalize(points[leg + 1].Position - points[leg].Position);
                return new Vector2(way.Y, -way.X);
            }
        }
    }
}
