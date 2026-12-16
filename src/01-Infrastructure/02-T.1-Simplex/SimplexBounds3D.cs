using System;

namespace BlackThunder.UniEngine.Simplex
{
    // A box along the axes.
    internal readonly struct SimplexBounds3D
    {
        // Front
        public Double3 Min { get; }
        public Double3 Max { get; }
        // Tells large boxes from small ones even when they are flat, unlike an area or a volume.
        public double Extent => Max.X - Min.X + Max.Y - Min.Y + Max.Z - Min.Z;


        // Content
        public SimplexBounds3D(Double3 min, Double3 max) => (Min, Max) = (min, max);
        public SimplexBounds3D(Simplex3D shape)
            : this(Double3.Min(Double3.Min(shape.A, shape.B), shape.C),
                Double3.Max(Double3.Max(shape.A, shape.B), shape.C)) { }

        public SimplexBounds3D Expand(double distance)
        {
            var margin = new Double3(distance, distance, distance);
            return new SimplexBounds3D(Min - margin, Max + margin);
        }

        public SimplexBounds3D Union(SimplexBounds3D other) =>
            new(Double3.Min(Min, other.Min), Double3.Max(Max, other.Max));

        public bool Overlaps(SimplexBounds3D other) =>
            Min.X <= other.Max.X && Max.X >= other.Min.X
            && Min.Y <= other.Max.Y && Max.Y >= other.Min.Y
            && Min.Z <= other.Max.Z && Max.Z >= other.Min.Z;

        public bool IsHit(Double3 origin, Double3 direction, double maxDistance)
        {
            var (near, far) = (0d, maxDistance);
            return Cut(Min.X, Max.X, origin.X, direction.X)
                && Cut(Min.Y, Max.Y, origin.Y, direction.Y)
                && Cut(Min.Z, Max.Z, origin.Z, direction.Z);

            // Keeps the part of the ray between two sides of the box.
            bool Cut(double min, double max, double start, double step)
            {
                if (step == 0d) return start >= min && start <= max;

                var (enter, leave) = ((min - start) / step, (max - start) / step);
                near = Math.Max(near, Math.Min(enter, leave));
                far = Math.Min(far, Math.Max(enter, leave));

                // A flat box is entered and left at the same place, which rounding must not turn around.
                return near <= far + 1e-9 * (1d + Math.Abs(far));
            }
        }
    }
}
