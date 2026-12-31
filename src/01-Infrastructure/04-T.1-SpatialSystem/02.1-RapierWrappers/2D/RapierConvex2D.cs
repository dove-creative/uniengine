using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // A convex shape: all points within the radius from the point, line or polygon its corners span. Polygons go
    // counterclockwise.
    internal readonly struct RapierConvex2D
    {
        // Front
        public Vector2[] Corners { get; }
        public float Radius { get; }
        public Vector2 Minimum { get; }
        public Vector2 Maximum { get; }

        // Internal
        private const float Shortest = 1e-6f;
        private const float Better = 1e-5f;


        // Content
        public RapierConvex2D(Vector2[] corners, float radius)
        {
            Corners = corners;
            Radius = radius;
            (Minimum, Maximum) = (corners[0], corners[0]);
            foreach (var corner in corners)
            {
                Minimum = Vector2.Min(Minimum, corner);
                Maximum = Vector2.Max(Maximum, corner);
            }

            Minimum -= new Vector2(radius);
            Maximum += new Vector2(radius);
        }

        public RapierConvex2D Moved(Converter<Vector2, Vector2> move) =>
            new(Array.ConvertAll(Corners, move), Radius);

        public bool IsWithin(Vector2 minimum, Vector2 maximum, float distance) =>
            Minimum.X <= maximum.X + distance && Maximum.X >= minimum.X - distance
            && Minimum.Y <= maximum.Y + distance && Maximum.Y >= minimum.Y - distance;

        // How far the shape reaches along the direction.
        public float Support(Vector2 direction)
        {
            var most = float.MinValue;
            foreach (var corner in Corners) most = MathF.Max(most, Vector2.Dot(corner, direction));
            return most + Radius;
        }

        // From the surface to the point, negative inside.
        public float Distance(Vector2 point)
        {
            if (Corners.Length == 1) return Vector2.Distance(point, Corners[0]) - Radius;

            var (nearest, beyond) = (float.MaxValue, float.MinValue);
            for (var index = 0; index < Corners.Length; index++)
            {
                var corner = Corners[index];
                var side = Corners[(index + 1) % Corners.Length] - corner;
                var along = Math.Clamp(Vector2.Dot(point - corner, side) / side.LengthSquared(), 0f, 1f);
                nearest = MathF.Min(nearest, Vector2.Distance(point, corner + side * along));
                beyond = MathF.Max(beyond, Vector2.Dot(point - corner, Outward(side)));
            }

            return (Corners.Length > 2 && beyond <= 0f ? beyond : nearest) - Radius;
        }

        // The gap to the other shape, negative if they overlap, and the direction to it that separates them best.
        public (float Gap, Vector2 Normal) Separation(in RapierConvex2D other)
        {
            var best = (Gap: float.MinValue, Normal: Vector2.UnitY);
            for (var index = 0; index < Corners.Length && Corners.Length > 1; index++)
                Consider(this, other, Outward(Corners[(index + 1) % Corners.Length] - Corners[index]));
            for (var index = 0; index < other.Corners.Length && other.Corners.Length > 1; index++)
                Consider(this, other,
                    -Outward(other.Corners[(index + 1) % other.Corners.Length] - other.Corners[index]));

            foreach (var from in Corners)
            {
                foreach (var to in other.Corners)
                {
                    var length = Vector2.Distance(from, to);
                    if (length > 0f) Consider(this, other, (to - from) / length);
                }
            }

            return best;

            void Consider(in RapierConvex2D first, in RapierConvex2D second, Vector2 normal)
            {
                var gap = -second.Support(-normal) - first.Support(normal);
                if (gap > best.Gap + Better) best = (gap, normal);
            }
        }

        // To the right of the side, which is outside of a polygon.
        public static Vector2 Outward(Vector2 side) => Vector2.Normalize(new Vector2(side.Y, -side.X));

        // From the middle of the corners to the nearest side.
        public static float Thickness(IReadOnlyList<Vector2> corners, float radius)
        {
            if (corners.Count < 3) return radius;

            var middle = Vector2.Zero;
            foreach (var corner in corners) middle += corner / corners.Count;
            var nearest = float.MaxValue;
            for (var index = 0; index < corners.Count; index++)
            {
                var outward = Outward(corners[(index + 1) % corners.Count] - corners[index]);
                nearest = MathF.Min(nearest, Vector2.Dot(corners[index] - middle, outward));
            }

            return nearest + radius;
        }

        // Moves the sides of a polygon inward, by less than its thickness.
        public static Vector2[] Inset(Vector2[] polygon, float inset)
        {
            var corners = new List<Vector2>(polygon);
            for (var index = 0; index < polygon.Length && inset > 0f; index++)
            {
                var outward = Outward(polygon[(index + 1) % polygon.Length] - polygon[index]);
                var limit = Vector2.Dot(polygon[index], outward) - inset;
                var kept = new List<Vector2>(corners.Count + 1);

                for (var number = 0; number < corners.Count; number++)
                {
                    var (from, to) = (corners[number], corners[(number + 1) % corners.Count]);
                    var (beyond, beyondNext) = (Vector2.Dot(from, outward) - limit, Vector2.Dot(to, outward) - limit);
                    if (beyond <= 0f) Keep(kept, from);
                    if (beyond > 0f != beyondNext > 0f)
                        Keep(kept, from + (to - from) * (beyond / (beyond - beyondNext)));
                }

                if (kept.Count > 1 && Same(kept[0], kept[^1])) kept.RemoveAt(kept.Count - 1);
                corners = kept;
            }

            return corners.ToArray();

            static void Keep(List<Vector2> kept, Vector2 corner)
            {
                if (kept.Count == 0 || !Same(kept[^1], corner)) kept.Add(corner);
            }

            static bool Same(Vector2 first, Vector2 second) =>
                Vector2.Distance(first, second) <= Shortest * (1f + first.Length());
        }
    }
}
