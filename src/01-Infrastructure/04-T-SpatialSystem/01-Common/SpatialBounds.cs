using System;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public enum SpatialBoundsMode { None, Logical, Physical }

    public readonly struct SpatialBounds<P>
    {
        public P Min { get; }
        public P Max { get; }
        public P Center => SpatialVector<P>.FromVector3(Minimum + (Maximum - Minimum) * 0.5f);
        public P Size => SpatialVector<P>.FromVector3(Maximum - Minimum);

        internal Vector3 Minimum => SpatialVector<P>.ToVector3(Min);
        internal Vector3 Maximum => SpatialVector<P>.ToVector3(Max);


        public SpatialBounds(P min, P max)
        {
            SpatialVector<P>.Validate(min, nameof(min));
            SpatialVector<P>.Validate(max, nameof(max));
            SpatialValidation.Size(SpatialVector<P>.ToVector3(max) - SpatialVector<P>.ToVector3(min), nameof(max));
            Min = min;
            Max = max;
        }

        public bool Contains(P point)
        {
            SpatialVector<P>.Validate(point, nameof(point));
            var position = SpatialVector<P>.ToVector3(point);
            return position == Vector3.Clamp(position, Minimum, Maximum);
        }

        public P Clamp(P point)
        {
            SpatialVector<P>.Validate(point, nameof(point));
            return SpatialVector<P>.FromVector3(Vector3.Clamp(SpatialVector<P>.ToVector3(point), Minimum, Maximum));
        }
    }
}
