using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyBindings2D : CollisionAgencyBindings<Vector2>
    {
        public CollisionAgencyWorldBindings2D World { get; }
        public Func<Transform2D, Vector2, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector2>>> OverlapBox { get; }
        public Func<Vector2, float, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector2>>> OverlapCircle { get; }
        public Func<
            Transform2D,
            Vector2,
            CapsuleDirection2D,
            SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector2>>> OverlapCapsule { get; }

        // Null when the engine cannot check moves.
        public CollisionMoveBindings2D Moves { get; }


        public CollisionAgencyBindings2D(
            Func<bool> isValid,
            Func<Vector2, Vector2, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit<Vector2>>> raycastAll,
            Func<Vector2, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapPoint,
            Func<Transform2D, Vector2, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapBox,
            Func<Vector2, float, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapCircle,
            Func<
                Transform2D,
                Vector2,
                CapsuleDirection2D,
                SpatialQueryFilter,
                IReadOnlyList<IColliderObject<Vector2>>> overlapCapsule,
            Func<Action<AgencyCollisionNotification<Vector2>>, Action> subscribe,
            CollisionAgencyWorldBindings2D world,
            Action release = null)
            : base(isValid, raycastAll, overlapPoint, subscribe,
                SpatialValidation.Required(world, nameof(world)).Update, release)
        {
            World = SpatialValidation.Required(world, nameof(world));
            OverlapBox = SpatialValidation.Required(overlapBox, nameof(overlapBox));
            OverlapCircle = SpatialValidation.Required(overlapCircle, nameof(overlapCircle));
            OverlapCapsule = SpatialValidation.Required(overlapCapsule, nameof(overlapCapsule));
        }

        public CollisionAgencyBindings2D(
            Func<bool> isValid,
            Func<Vector2, Vector2, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit<Vector2>>> raycastAll,
            Func<Vector2, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapPoint,
            Func<Transform2D, Vector2, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapBox,
            Func<Vector2, float, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapCircle,
            Func<
                Transform2D,
                Vector2,
                CapsuleDirection2D,
                SpatialQueryFilter,
                IReadOnlyList<IColliderObject<Vector2>>> overlapCapsule,
            Func<Action<AgencyCollisionNotification<Vector2>>, Action> subscribe,
            CollisionAgencyWorldBindings2D world,
            Action release,
            CollisionMoveBindings2D moves)
            : this(isValid, raycastAll, overlapPoint, overlapBox, overlapCircle, overlapCapsule, subscribe, world,
                release) =>
            Moves = SpatialValidation.Required(moves, nameof(moves));

        internal override IColliderObject<Vector2> CreateBoundaryBox(Vector2 center, Vector2 size) =>
            World.CreateBox(new Transform2D(center, 0f), size);
    }
}
