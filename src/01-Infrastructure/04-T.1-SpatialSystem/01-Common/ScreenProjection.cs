using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // What a screen position leads to in a space: a ray in 3D, and only a point in 2D, which has no depth.
    public readonly struct ScreenProjection<TPosition>
    {
        public TPosition Origin { get; }
        public TPosition Direction { get; }
        public float MaxDistance { get; }
        public object ViewIdentity { get; }
        internal bool IsRay { get; }


        internal ScreenProjection(TPosition origin, object viewIdentity) : this()
        {
            Origin = origin;
            ViewIdentity = viewIdentity;
        }

        internal ScreenProjection(TPosition origin, TPosition direction, float maxDistance, object viewIdentity)
            : this(origin, viewIdentity)
        {
            Direction = direction;
            MaxDistance = maxDistance;
            IsRay = true;
        }
    }

    public static class ScreenProjection
    {
        public static ScreenProjection<Vector2> Point(Vector2 point, object viewIdentity = null)
        {
            SpatialValidation.Vector(point, nameof(point));
            return new ScreenProjection<Vector2>(point, viewIdentity);
        }

        public static ScreenProjection<Vector3> Ray(Vector3 origin, Vector3 direction,
            float maxDistance = float.PositiveInfinity, object viewIdentity = null)
        {
            SpatialValidation.Vector(origin, nameof(origin));
            SpatialValidation.Vector(direction, nameof(direction));
            SpatialValidation.Distance(maxDistance, nameof(maxDistance));
            var normalized = SpatialValidation.Direction(direction, nameof(direction));
            return new ScreenProjection<Vector3>(origin, normalized, maxDistance, viewIdentity);
        }
    }
}
