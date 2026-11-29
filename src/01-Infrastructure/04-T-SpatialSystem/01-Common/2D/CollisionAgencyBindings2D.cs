using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyBindings2D
    {
        public CollisionAgencyWorldBindings2D World { get; }
        public Func<bool> IsValid { get; }
        public Func<Vector2, Vector2, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit2D>> RaycastAll { get; }
        public Func<Transform2D, Vector2, SpatialQueryFilter, IReadOnlyList<IColliderComponent2D>> OverlapBox { get; }
        public Func<Vector2, float, SpatialQueryFilter, IReadOnlyList<IColliderComponent2D>> OverlapCircle { get; }
        public Func<
            Transform2D,
            Vector2,
            CapsuleDirection2D,
            SpatialQueryFilter,
            IReadOnlyList<IColliderComponent2D>> OverlapCapsule { get; }
        public Func<Action<AgencyCollisionNotification2D>, Action> Subscribe { get; }
        public Action Release { get; }


        public CollisionAgencyBindings2D(
            Func<bool> isValid,
            Func<Vector2, Vector2, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit2D>> raycastAll,
            Func<Transform2D, Vector2, SpatialQueryFilter, IReadOnlyList<IColliderComponent2D>> overlapBox,
            Func<Vector2, float, SpatialQueryFilter, IReadOnlyList<IColliderComponent2D>> overlapCircle,
            Func<
                Transform2D,
                Vector2,
                CapsuleDirection2D,
                SpatialQueryFilter,
                IReadOnlyList<IColliderComponent2D>> overlapCapsule,
            Func<Action<AgencyCollisionNotification2D>, Action> subscribe,
            CollisionAgencyWorldBindings2D world,
            Action release = null)
        {
            World = SpatialValidation.Required(world, nameof(world));
            IsValid = SpatialValidation.Required(isValid, nameof(isValid));
            RaycastAll = SpatialValidation.Required(raycastAll, nameof(raycastAll));
            OverlapBox = SpatialValidation.Required(overlapBox, nameof(overlapBox));
            OverlapCircle = SpatialValidation.Required(overlapCircle, nameof(overlapCircle));
            OverlapCapsule = SpatialValidation.Required(overlapCapsule, nameof(overlapCapsule));
            Subscribe = SpatialValidation.Required(subscribe, nameof(subscribe));
            Release = release;
        }
    }
}
