using System;
using System.Numerics;

namespace BlackThunder.UniEngine.Simplex
{
    // Corners are given in single precision. Their differences and products are kept in double precision, so that
    // which side of a plane a corner lies on does not depend on rounding here.
    internal readonly struct Double3
    {
        // Front
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double LengthSquared => Dot(this, this);
        public double Length => Math.Sqrt(LengthSquared);


        // Content
        public Double3(double x, double y, double z) => (X, Y, Z) = (x, y, z);

        public static double Dot(Double3 a, Double3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static Double3 Cross(Double3 a, Double3 b) =>
            new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public static Double3 Min(Double3 a, Double3 b) =>
            new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
        public static Double3 Max(Double3 a, Double3 b) =>
            new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

        public static Double3 operator +(Double3 a, Double3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Double3 operator -(Double3 a, Double3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Double3 operator *(Double3 a, double scale) => new(a.X * scale, a.Y * scale, a.Z * scale);

        public static implicit operator Double3(Vector3 value) => new(value.X, value.Y, value.Z);
        public static explicit operator Vector3(Double3 value) => new((float)value.X, (float)value.Y, (float)value.Z);
    }
}
