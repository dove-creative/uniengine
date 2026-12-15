using System;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public enum SpatialBoundsMode { None, Logical, Physical }

    public readonly struct SpatialBoundsRequest<TPosition>
    {
        public SpatialBoundsMode Mode { get; }
        public SpatialBounds<TPosition>? Bounds { get; }


        public SpatialBoundsRequest(SpatialBoundsMode mode, SpatialBounds<TPosition>? bounds = null)
        {
            SpatialValidation.EnumValue(mode, nameof(mode));
            if (mode != SpatialBoundsMode.None && !bounds.HasValue)
                throw new ArgumentNullException(nameof(bounds), "Logical and physical bounds require a range.");
            Mode = mode;
            Bounds = mode == SpatialBoundsMode.None ? null : bounds;
        }
    }

    public readonly struct SpatialBounds<TPosition>
    {
        public TPosition Min { get; }
        public TPosition Max { get; }
        public TPosition Center => SpatialVector<TPosition>.FromVector3(Minimum + (Maximum - Minimum) * 0.5f);
        public TPosition Size => SpatialVector<TPosition>.FromVector3(Maximum - Minimum);

        internal Vector3 Minimum => SpatialVector<TPosition>.ToVector3(Min);
        internal Vector3 Maximum => SpatialVector<TPosition>.ToVector3(Max);


        public SpatialBounds(TPosition min, TPosition max)
        {
            SpatialVector<TPosition>.Validate(min, nameof(min));
            SpatialVector<TPosition>.Validate(max, nameof(max));
            SpatialValidation.Size(
                SpatialVector<TPosition>.ToVector3(max) - SpatialVector<TPosition>.ToVector3(min), nameof(max));
            Min = min;
            Max = max;
        }

        public bool Contains(TPosition point)
        {
            SpatialVector<TPosition>.Validate(point, nameof(point));
            var position = SpatialVector<TPosition>.ToVector3(point);
            return position == Vector3.Clamp(position, Minimum, Maximum);
        }

        public TPosition Clamp(TPosition point)
        {
            SpatialVector<TPosition>.Validate(point, nameof(point));
            return SpatialVector<TPosition>.FromVector3(
                Vector3.Clamp(SpatialVector<TPosition>.ToVector3(point), Minimum, Maximum));
        }
    }
}
