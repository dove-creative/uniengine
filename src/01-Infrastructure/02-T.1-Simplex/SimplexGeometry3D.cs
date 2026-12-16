using System;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Simplex
{
    internal static class SimplexGeometry3D
    {
        // Internal
        // The share of a triangle or a length that is taken for rounding.
        private const double Slack = 1e-9;


        // Content --------------------
        // Distance
        public static double GetDistanceSquared(Simplex3D shape, Double3 position) =>
            (GetNearest(shape, position) - position).LengthSquared;

        public static Double3 GetNearest(Simplex3D shape, Double3 position)
        {
            Double3 a = shape.A, b = shape.B, c = shape.C;
            if (shape.Count == 1) return a;
            if (shape.Count == 2) return GetNearest(a, b, position);

            var normal = Double3.Cross(b - a, c - a);

            // A triangle without an area has only sides.
            if (normal.LengthSquared > 0d)
            {
                var foot = position - normal * (Double3.Dot(position - a, normal) / normal.LengthSquared);
                if (IsInside(a, b, c, normal, foot)) return foot;
            }

            var nearest = GetNearest(a, b, position);
            TakeNearer(GetNearest(b, c, position));
            TakeNearer(GetNearest(c, a, position));

            return nearest;

            void TakeNearer(Double3 other)
            {
                if ((other - position).LengthSquared < (nearest - position).LengthSquared) nearest = other;
            }
        }

        private static Double3 GetNearest(Double3 from, Double3 to, Double3 position)
        {
            var line = to - from;
            var length = line.LengthSquared;
            if (length == 0d) return from;

            return from + line * Math.Clamp(Double3.Dot(position - from, line) / length, 0d, 1d);
        }

        // From a line segment to the shape.
        public static double GetDistanceSquared(Simplex3D shape, Double3 from, Double3 to)
        {
            Double3 a = shape.A, b = shape.B, c = shape.C;
            if (shape.Count == 1) return (GetNearest(from, to, a) - a).LengthSquared;
            if (shape.Count == 2) return GetDistanceSquared(a, b, from, to);
            if (IsCut()) return 0d;

            var ends = Math.Min(GetDistanceSquared(shape, from), GetDistanceSquared(shape, to));
            var sides = Math.Min(GetDistanceSquared(a, b, from, to),
                Math.Min(GetDistanceSquared(b, c, from, to), GetDistanceSquared(c, a, from, to)));
            return Math.Min(ends, sides);

            bool IsCut()
            {
                var normal = Double3.Cross(b - a, c - a);
                var (start, end) = (Double3.Dot(from - a, normal), Double3.Dot(to - a, normal));
                if (start * end >= 0d) return false;

                return IsInside(a, b, c, normal, from + (to - from) * (start / (start - end)));
            }
        }

        private static double GetDistanceSquared(Double3 a, Double3 b, Double3 from, Double3 to)
        {
            var result = Math.Min(
                Math.Min((GetNearest(a, b, from) - from).LengthSquared, (GetNearest(a, b, to) - to).LengthSquared),
                Math.Min((GetNearest(from, to, a) - a).LengthSquared, (GetNearest(from, to, b) - b).LengthSquared));

            // Otherwise the nearest places are between the ends of both.
            var (first, second, gap) = (b - a, to - from, a - from);
            var (firstLength, secondLength) = (first.LengthSquared, second.LengthSquared);
            var shared = Double3.Dot(first, second);
            var divisor = firstLength * secondLength - shared * shared;
            if (!(divisor > 0d)) return result;

            var (firstGap, secondGap) = (Double3.Dot(first, gap), Double3.Dot(second, gap));
            var rate = (shared * secondGap - secondLength * firstGap) / divisor;
            var otherRate = (firstLength * secondGap - shared * firstGap) / divisor;
            if (rate <= 0d || rate >= 1d || otherRate <= 0d || otherRate >= 1d) return result;

            return Math.Min(result, (gap + first * rate - second * otherRate).LengthSquared);
        }

        // The position has to be in the plane of the triangle.
        private static bool IsInside(Double3 a, Double3 b, Double3 c, Double3 normal, Double3 position)
        {
            var limit = -Slack * normal.LengthSquared;
            return IsOnInnerSide(a, b) && IsOnInnerSide(b, c) && IsOnInnerSide(c, a);

            bool IsOnInnerSide(Double3 from, Double3 to) =>
                Double3.Dot(Double3.Cross(to - from, position - from), normal) >= limit;
        }

        // Box
        // Two convex shapes are apart when they are apart along one of these directions.
        public static bool OverlapsBox(Simplex3D shape, Double3 center, Quaternion rotation, Double3 half)
        {
            Double3 right = Vector3.Transform(Vector3.UnitX, rotation);
            Double3 up = Vector3.Transform(Vector3.UnitY, rotation);
            Double3 forward = Vector3.Transform(Vector3.UnitZ, rotation);
            var (a, b, c) = (ToBox(shape.A), ToBox(shape.B), ToBox(shape.C));
            var (ab, bc, ca) = (b - a, c - b, a - c);

            return !IsApart(new Double3(1d, 0d, 0d)) && !IsApart(new Double3(0d, 1d, 0d))
                && !IsApart(new Double3(0d, 0d, 1d)) && !IsApart(Double3.Cross(ab, bc))
                && !IsApartAcross(ab) && !IsApartAcross(bc) && !IsApartAcross(ca);

            Double3 ToBox(Double3 corner)
            {
                var offset = corner - center;
                return new Double3(Double3.Dot(offset, right), Double3.Dot(offset, up), Double3.Dot(offset, forward));
            }

            // Across a side of the shape and a side of the box.
            bool IsApartAcross(Double3 side) =>
                IsApart(new Double3(0d, -side.Z, side.Y)) || IsApart(new Double3(side.Z, 0d, -side.X))
                || IsApart(new Double3(-side.Y, side.X, 0d));

            bool IsApart(Double3 direction)
            {
                var size = new Double3(Math.Abs(direction.X), Math.Abs(direction.Y), Math.Abs(direction.Z));
                var reach = Double3.Dot(half, size) + Slack * (size.X + size.Y + size.Z);
                var (x, y, z) = (Double3.Dot(a, direction), Double3.Dot(b, direction), Double3.Dot(c, direction));

                return Math.Min(x, Math.Min(y, z)) > reach || Math.Max(x, Math.Max(y, z)) < -reach;
            }
        }

        // Ray
        // Both sides of a triangle are hit.
        public static bool TryHit(
            Simplex3D shape, Double3 origin, Double3 direction, out double distance, out Double3 normal)
        {
            (distance, normal) = (0d, default);
            if (shape.Count < 3) return false;

            Double3 a = shape.A, b = shape.B, c = shape.C;
            var cross = Double3.Cross(b - a, c - a);
            var slope = Double3.Dot(direction, cross);
            if (slope == 0d) return false;

            distance = Double3.Dot(a - origin, cross) / slope;
            if (!(distance >= 0d) || !IsInside(a, b, c, cross, origin + direction * distance)) return false;

            normal = cross * (-Math.Sign(slope) / cross.Length);
            return true;
        }

        // Crossing
        // Each triangle has to reach to both sides of the other one's plane. Both cut the line that the planes have in
        // common, and where the two cuts overlap, the triangles pass through each other.
        public static bool TryCross(Simplex3D first, Simplex3D second, out SimplexCrossing3D crossing)
        {
            crossing = default;
            if (first.Count < 3 || second.Count < 3) return false;

            var tolerance = Math.Max(UniMath.Epsilon, 1e-6 * Math.Max(GetReach(first), GetReach(second)));
            if (!TryGetNormal(first, tolerance, out var firstNormal)) return false;
            if (!TryGetNormal(second, tolerance, out var secondNormal)) return false;
            if (!TryCut(first, second.A, secondNormal, tolerance, out var cut, out var wayOut)) return false;
            if (!TryCut(second, first.A, firstNormal, tolerance, out var otherCut, out var otherWayOut)) return false;

            var line = Double3.Cross(firstNormal, secondNormal);
            line *= 1d / line.Length;
            var origin = cut.From;
            var (from, to) = GetPlaces(cut);
            var (otherFrom, otherTo) = GetPlaces(otherCut);
            var (start, end) = (Math.Max(from, otherFrom), Math.Min(to, otherTo));
            if (end - start <= tolerance) return false;

            // Where the second one leaves the first on a shorter way, the first one can as well go the other way.
            if (otherWayOut.Length < wayOut.Length) wayOut = otherWayOut * -1d;
            var depth = wayOut.Length;
            crossing = new SimplexCrossing3D((Vector3)(origin + line * start), (Vector3)(origin + line * end),
                (Vector3)(wayOut * (1d / depth)), (float)depth);
            return true;

            (double, double) GetPlaces((Double3 From, Double3 To) each)
            {
                var (one, other) = (Double3.Dot(each.From - origin, line), Double3.Dot(each.To - origin, line));
                return (Math.Min(one, other), Math.Max(one, other));
            }
        }

        // Far from the origin, positions that are meant to be the same differ by more.
        private static double GetReach(Simplex3D shape)
        {
            return Math.Max(GetLargest(shape.A), Math.Max(GetLargest(shape.B), GetLargest(shape.C)));

            static double GetLargest(Vector3 corner) =>
                Math.Max(Math.Abs(corner.X), Math.Max(Math.Abs(corner.Y), Math.Abs(corner.Z)));
        }

        private static bool TryGetNormal(Simplex3D shape, double tolerance, out Double3 normal)
        {
            Double3 a = shape.A, b = shape.B, c = shape.C;
            normal = Double3.Cross(b - a, c - a);
            var length = normal.Length;
            var longest = Math.Sqrt(
                Math.Max((b - a).LengthSquared, Math.Max((c - b).LengthSquared, (a - c).LengthSquared)));

            // A triangle that is this narrow has no direction to rely on.
            if (length <= tolerance * longest) return false;

            normal *= 1d / length;
            return true;
        }

        // Where a triangle cuts a plane, and the shortest way on which it leaves the plane.
        private static bool TryCut(Simplex3D shape, Double3 origin, Double3 normal, double tolerance,
            out (Double3 From, Double3 To) cut, out Double3 wayOut)
        {
            Double3 a = shape.A, b = shape.B, c = shape.C;
            var (heightA, heightB, heightC) = (GetHeight(a), GetHeight(b), GetHeight(c));
            var lowest = Math.Min(heightA, Math.Min(heightB, heightC));
            var highest = Math.Max(heightA, Math.Max(heightB, heightC));
            (cut, wayOut) = (default, default);
            if (!(lowest < 0d && highest > 0d)) return false;

            wayOut = normal * -(highest < -lowest ? highest : lowest);

            // With corners on both sides, this passes the plane at exactly two places.
            var count = 0;
            var (start, end) = (default(Double3), default(Double3));
            Visit(a, heightA, b, heightB);
            Visit(b, heightB, c, heightC);
            Visit(c, heightC, a, heightA);
            cut = (start, end);
            return true;

            void Visit(Double3 from, double height, Double3 to, double otherHeight)
            {
                if (height != 0d && height * otherHeight >= 0d) return;

                var place = height == 0d ? from : from + (to - from) * (height / (height - otherHeight));
                if (count++ == 0) start = place;
                else end = place;
            }

            double GetHeight(Double3 corner)
            {
                var height = Double3.Dot(corner - origin, normal);
                return Math.Abs(height) <= tolerance ? 0d : height;
            }
        }
    }
}
