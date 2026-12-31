using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // Checks of the moves of one collider, for the engines that support them. Every check sees the current
    // poses, and the contacts it discovers are reported by the next update or refresh.
    public class CollisionMoveBindings2D
    {
        // Applies poses and settings and reports contacts without advancing time.
        public Action Refresh { get; }

        // The collider, the translation and the contact margin; null when nothing blocks.
        public Func<IColliderObject<Vector2>, Vector2, float, AgencyMoveHit2D?> CastMove { get; }

        // The collider, the degrees to turn around its pose and the contact margin; null when nothing blocks.
        public Func<IColliderObject<Vector2>, float, float, AgencyMoveHit2D?> CastRotate { get; }

        // Finds the other colliders within the distance from the surface of the collider.
        public Func<IColliderObject<Vector2>, float, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector2>>> OverlapCollider { get; }


        public CollisionMoveBindings2D(
            Action refresh,
            Func<IColliderObject<Vector2>, Vector2, float, AgencyMoveHit2D?> castMove,
            Func<IColliderObject<Vector2>, float, float, AgencyMoveHit2D?> castRotate,
            Func<IColliderObject<Vector2>, float, SpatialQueryFilter,
                IReadOnlyList<IColliderObject<Vector2>>> overlapCollider)
        {
            Refresh = SpatialValidation.Required(refresh, nameof(refresh));
            CastMove = SpatialValidation.Required(castMove, nameof(castMove));
            CastRotate = SpatialValidation.Required(castRotate, nameof(castRotate));
            OverlapCollider = SpatialValidation.Required(overlapCollider, nameof(overlapCollider));
        }
    }

    public readonly struct AgencyMoveHit2D
    {
        public IColliderObject<Vector2> Collider { get; }
        public float Fraction { get; }
        public Vector2 Point { get; }
        public Vector2 Normal { get; }


        public AgencyMoveHit2D(IColliderObject<Vector2> collider, float fraction, Vector2 point, Vector2 normal)
        {
            Collider = collider ?? throw new ArgumentNullException(nameof(collider));
            SpatialValidation.Nonnegative(fraction, nameof(fraction));
            SpatialValidation.Vector(point, nameof(point));
            SpatialValidation.Vector(normal, nameof(normal));
            Fraction = fraction;
            Point = point;
            Normal = normal;
        }
    }
}
