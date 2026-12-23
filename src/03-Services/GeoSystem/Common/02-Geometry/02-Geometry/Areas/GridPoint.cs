using System;
using System.Numerics;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    // A point on a fine grid. Every question about such points has an exact answer, so lines that nearly lie on each
    // other never contradict each other.
    internal readonly struct GridPoint : IEquatable<GridPoint>, IComparable<GridPoint>
    {
        // Front
        public readonly long X;
        public readonly long Y;

        // Internal
        // How many steps of the grid lie in a unit of length. Up to 4096 units from 0 a float has every point of the
        // grid, and up to 100,000 all answers are exact.
        private const double Scale = 4096d;


        // Content --------------------
        // Conversions
        public GridPoint(long x, long y) => (X, Y) = (x, y);
        public GridPoint(Vector2 position) : this(
            (long)Math.Round(position.X * Scale), (long)Math.Round(position.Y * Scale)) { }

        public Vector2 ToPosition() => new((float)(X / Scale), (float)(Y / Scale));
        public override string ToString() => ToPosition().ToString();

        // Questions
        // Twice the area of a triangle, which is positive when c lies on the left of the way from a to b.
        public static long Cross(GridPoint a, GridPoint b, GridPoint c) =>
            (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

        public static double GetDistanceSquared(GridPoint one, GridPoint other)
        {
            double x = one.X - other.X, y = one.Y - other.Y;
            return x * x + y * y;
        }

        // Comparison
        public int CompareTo(GridPoint other) => X != other.X ? X.CompareTo(other.X) : Y.CompareTo(other.Y);
        public bool Equals(GridPoint other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is GridPoint other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y);
        public static bool operator ==(GridPoint one, GridPoint other) => one.Equals(other);
        public static bool operator !=(GridPoint one, GridPoint other) => !one.Equals(other);
    }
}
