using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A line that is painted on the ground.
    /// </summary>
    public class DesignLine
    {
        // Front
        public RoadMaterial Material { get; }
        public IReadOnlyList<DesignPoint> Points { get; }
        public float Width { get; }
        /// <summary>
        /// How far to the right of the points the middle of the paint lies. The outer lines of an Avenue lie inside of
        /// it with their whole width.
        /// </summary>
        public float Middle { get; }

        // Internal
        internal const float DefaultWidth = 0.15f;
        private const float MinGap = 0.0001f;
        // How far the corner of a bend may lie away, in widths of the line. The one of a sharper bend is cut off.
        private const float LongestCorner = 4f;
        // On the inside of a bend it can lie farther away.
        private const float LongestInnerCorner = 10f;


        // Content --------------------
        // Construction
        internal DesignLine(
            RoadMaterial material, IEnumerable<DesignPoint> points, float middle = 0f, float width = DefaultWidth) =>
            (Material, Points, Middle, Width) = (material, Tidy(points).ToArray(), middle, width);

        // Its pattern starts at its own start.
        internal static DesignLine Create(
            RoadMaterial material, IReadOnlyList<Vector2> positions, float middle = 0f, float width = DefaultWidth)
        {
            var along = 0f;
            return new DesignLine(material, positions.Select((position, i) =>
            {
                if (i > 0) along += Vector2.Distance(positions[i - 1], position);
                return new DesignPoint(position, new Vector2(0f, along));
            }), middle, width);
        }

        private static IEnumerable<DesignPoint> Tidy(IEnumerable<DesignPoint> points)
        {
            Vector2? last = null;

            foreach (var point in points)
            {
                if (last is { } before && Vector2.Distance(before, point.Position) <= MinGap) continue;
                last = point.Position;
                yield return point;
            }
        }

        // Paint --------------------
        // The whole width of the line on the ground, or nothing for a line without a length.
        internal DesignFace CreateFace()
        {
            if (Points.Count < 2) return null;
            var isClosed = Points.Count > 3
                && Vector2.Distance(Points[0].Position, Points[Points.Count - 1].Position) <= MinGap;

            return DesignFace.CreateBetween(
                Material, CreateSide(Middle - Width / 2f, 0f), CreateSide(Middle + Width / 2f, Width));

            DesignPoint[] CreateSide(float side, float across) => Points.SelectMany((point, i) =>
                GetRights(i, side, isClosed).Select(right =>
                    new DesignPoint(point.Position + right * side, new Vector2(across, point.Pattern.Y)))).ToArray();
        }

        // At a bend it leads to where the right sides before and behind it meet. A sharp bend has two such ways, which
        // only are the same on its inside.
        private IEnumerable<Vector2> GetRights(int index, float side, bool isClosed)
        {
            var last = Points.Count - 2;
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
                var way = Vector2.Normalize(Points[leg + 1].Position - Points[leg].Position);
                return new Vector2(way.Y, -way.X);
            }
        }
    }
}
