using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // One convex shape of a composite collider, placed in the local space of that collider. It consists of all points
    // within the radius from the shape its corners span: a point for a circle, a line for a capsule and a polygon
    // for everything else. Rotations are degrees around the offset, counterclockwise.
    public sealed class CompositePart2D
    {
        // Front
        // Counterclockwise, without corners on a straight side.
        public IReadOnlyList<Vector2> Corners { get; }
        public float Radius { get; }

        // Internal
        // The sine of the angle up to which two sides count as one. Engines may leave out such flat corners themselves.
        private const double Straight = 0.03;


        // Content
        private CompositePart2D(Vector2[] corners, float radius)
        {
            Corners = Array.AsReadOnly(corners);
            Radius = radius;
        }

        public static CompositePart2D Box(Vector2 size, Vector2 offset = default, float rotation = 0f)
        {
            ValidateSize(size);
            var half = size * 0.5f;
            return new CompositePart2D(Place(offset, rotation,
                -half, new Vector2(half.X, -half.Y), half, new Vector2(-half.X, half.Y)), 0f);
        }

        public static CompositePart2D Circle(float radius, Vector2 offset = default)
        {
            SpatialValidation.Positive(radius, nameof(radius));
            return new CompositePart2D(Place(offset, 0f, Vector2.Zero), radius);
        }

        // The size covers the round ends. A capsule not longer than it is wide is a circle.
        public static CompositePart2D Capsule(Vector2 size, CapsuleDirection2D direction = CapsuleDirection2D.Vertical,
            Vector2 offset = default, float rotation = 0f)
        {
            ValidateSize(size);
            SpatialValidation.EnumValue(direction, nameof(direction));
            var vertical = direction == CapsuleDirection2D.Vertical;
            var radius = (vertical ? size.X : size.Y) * 0.5f;
            var half = (vertical ? size.Y : size.X) * 0.5f - radius;
            if (half <= 0f) return Circle(radius, offset);
            var end = (vertical ? Vector2.UnitY : Vector2.UnitX) * half;
            return new CompositePart2D(Place(offset, rotation, -end, end), radius);
        }

        // The corners go around the shape in either direction. A shape with a dent is made of several polygons.
        public static CompositePart2D Polygon(params Vector2[] corners)
        {
            SpatialValidation.Required(corners, nameof(corners));
            foreach (var corner in corners) SpatialValidation.Vector(corner, nameof(corners));

            var kept = new List<Vector2>(corners);
            for (var index = 0; index < kept.Count;)
            {
                // Taking a corner away changes the angle at its neighbors, so the check starts over.
                if (kept.Count >= 3 && Turn(kept, index) != 0) index++;
                else if (kept.Count < 3) break;
                else { kept.RemoveAt(index); index = 0; }
            }

            var turns = 0d;
            var side = kept.Count < 3 ? 0 : Turn(kept, 0);
            for (var index = 0; index < kept.Count && side != 0; index++)
            {
                if (Turn(kept, index) != side) side = 0;
                else turns += Angle(kept, index);
            }

            // Corners that go around twice also turn to one side only.
            if (side == 0 || Math.Abs(turns) > Math.PI * 3d)
                throw new ArgumentException("The corners do not go around a convex shape.", nameof(corners));

            if (side < 0) kept.Reverse();
            return new CompositePart2D(kept.ToArray(), 0f);
        }

        private static void ValidateSize(Vector2 size)
        {
            SpatialValidation.Positive(size.X, nameof(size));
            SpatialValidation.Positive(size.Y, nameof(size));
        }

        private static Vector2[] Place(Vector2 offset, float rotation, params Vector2[] corners)
        {
            SpatialValidation.Vector(offset, nameof(offset));
            SpatialValidation.Finite(rotation, nameof(rotation));
            var radians = rotation * (MathF.PI / 180f);
            var (sin, cos) = rotation == 0f ? (0f, 1f) : (MathF.Sin(radians), MathF.Cos(radians));
            return Array.ConvertAll(corners, corner =>
                offset + new Vector2(corner.X * cos - corner.Y * sin, corner.X * sin + corner.Y * cos));
        }

        // Whether the sides turn left (1) or right (-1) at the corner, or go straight on (0).
        private static int Turn(List<Vector2> corners, int index)
        {
            var (inX, inY, outX, outY) = Sides(corners, index);
            var cross = inX * outY - inY * outX;
            var limit = Straight * Math.Sqrt((inX * inX + inY * inY) * (outX * outX + outY * outY));
            return Math.Abs(cross) <= limit ? 0 : Math.Sign(cross);
        }

        private static double Angle(List<Vector2> corners, int index)
        {
            var (inX, inY, outX, outY) = Sides(corners, index);
            return Math.Atan2(inX * outY - inY * outX, inX * outX + inY * outY);
        }

        private static (double, double, double, double) Sides(List<Vector2> corners, int index)
        {
            var before = corners[(index + corners.Count - 1) % corners.Count];
            var corner = corners[index];
            var after = corners[(index + 1) % corners.Count];
            return ((double)corner.X - before.X, (double)corner.Y - before.Y,
                (double)after.X - corner.X, (double)after.Y - corner.Y);
        }
    }
}
