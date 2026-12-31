using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Tells the contacts on the outline of a composite shape from those with sides that other parts cover. The engine
    // looks at every part alone and reports both, so whatever slides across the parts would catch on the covered ones.
    internal static class RapierSeams2D
    {
        // Internal
        private const float Tolerance = 2e-3f;
        // The engine keeps a normal until the shapes have turned by one degree.
        private const float SameDirection = 0.02f;
        // Something round that passes the end of a part gets a normal that leans more and more.
        private const float Upright = 3e-3f;
        // How far next to a contact a side has to lie open, and how close to its end that cannot be told.
        private const float ProbeStep = 4e-3f;
        private const float SideEnd = 3e-3f;
        // Parts with a gap up to the wide one still cover each other.
        private const float NarrowGap = 1e-4f;
        private const float WideGap = 2e-3f;
        // How far apart the shapes of a contact may be.
        private const float ContactDistance = 0.02f;


        // Content
        // The normal points out of the parts, and everything is in one space. Corners that almost meet can also get a
        // normal that fits no part at all.
        public static bool IsCovered(IReadOnlyList<RapierConvex2D> parts, Vector2 point, Vector2 normal)
        {
            var (near, fitting) = (0, 0);
            for (var index = 0; index < parts.Count; index++)
            {
                if (!Contains(parts[index], point)) continue;

                near++;
                if (RisesAbove(parts[index], point, normal, SameDirection)) continue;
                if (IsVisible(parts, index, point, normal)) return false;
                fitting++;
            }

            return near > 1 || near > fitting;
        }

        private static bool Contains(in RapierConvex2D part, Vector2 point) =>
            part.IsWithin(point, point, Tolerance) && part.Distance(point) <= Tolerance;

        // Whether the contact is on the outline of the part and of all parts together.
        private static bool IsVisible(IReadOnlyList<RapierConvex2D> parts, int index, Vector2 point, Vector2 normal)
        {
            var part = parts[index];
            for (var number = 0; number < part.Corners.Length && part.Corners.Length > 1; number++)
            {
                var corner = part.Corners[number];
                var side = part.Corners[(number + 1) % part.Corners.Length] - corner;
                var outward = RapierConvex2D.Outward(side);
                if (Vector2.Dot(outward, normal) <= 0f
                    || MathF.Abs(outward.X * normal.Y - outward.Y * normal.X) > Upright) continue;

                var length = side.Length();
                var along = side / length;
                var at = Vector2.Dot(point - corner, along);
                if (at < -Tolerance || at > length + Tolerance) continue;

                // The outline goes along the side if nothing lies on it next to the point.
                var start = corner + outward * part.Radius;
                var (before, after) = (at - ProbeStep, at + ProbeStep);
                if (before < SideEnd && after > length - SideEnd)
                    return !Covers(parts, index, start + side * 0.5f, outward);
                return before >= SideEnd && !Covers(parts, index, start + along * before, outward)
                    || after <= length - SideEnd && !Covers(parts, index, start + along * after, outward);
            }

            // Otherwise it is the foremost corner of the part, and has to be that of all parts around the point.
            for (var other = 0; other < parts.Count; other++)
            {
                if (RisesAbove(parts[other], point, normal, Upright) && Contains(parts[other], point)) return false;
            }

            return true;
        }

        // Whether the part reaches farther along the normal than the point does, not counting a slight slope.
        private static bool RisesAbove(in RapierConvex2D part, Vector2 point, Vector2 normal, float slope)
        {
            foreach (var corner in part.Corners)
            {
                var way = corner - point;
                if (Vector2.Dot(way, normal) + part.Radius > way.Length() * slope + NarrowGap) return true;
            }

            return false;
        }

        // Whether another part lies on the point of a side.
        private static bool Covers(IReadOnlyList<RapierConvex2D> parts, int side, Vector2 point, Vector2 outward)
        {
            for (var index = 0; index < parts.Count; index++)
            {
                if (index != side && parts[index].IsWithin(point, point, WideGap)
                    && (parts[index].Distance(point + outward * NarrowGap) <= 0f
                        || parts[index].Distance(point + outward * WideGap) <= 0f)) return true;
            }

            return false;
        }

        // Whether the shapes touch somewhere on both of their outlines.
        public static bool TouchOutside(IReadOnlyList<RapierConvex2D> first, IReadOnlyList<RapierConvex2D> second)
        {
            foreach (var one in first)
            {
                foreach (var other in second)
                {
                    if (!one.IsWithin(other.Minimum, other.Maximum, ContactDistance)) continue;

                    var (gap, normal) = one.Separation(other);
                    if (gap <= ContactDistance && (Touches(one, other, normal, gap, first, second)
                        || Touches(other, one, -normal, gap, second, first))) return true;
                }
            }

            return false;
        }

        // Whether a foremost corner of the shape touches the other one on both outlines.
        private static bool Touches(in RapierConvex2D shape, in RapierConvex2D other, Vector2 normal, float gap,
            IReadOnlyList<RapierConvex2D> parts, IReadOnlyList<RapierConvex2D> otherParts)
        {
            var reach = shape.Support(normal) - shape.Radius;
            foreach (var corner in shape.Corners)
            {
                if (Vector2.Dot(corner, normal) < reach - Tolerance) continue;

                var point = corner + normal * shape.Radius;
                var facing = point + normal * gap;
                if (other.Distance(facing) <= Tolerance && !IsCovered(parts, point, normal)
                    && !IsCovered(otherParts, facing, -normal)) return true;
            }

            return false;
        }
    }
}
