using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyBindings3D
    {
        public CollisionAgencyWorldBindings3D World { get; }
        public Func<bool> IsValid { get; }
        public Func<Vector3, Vector3, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit3D>> RaycastAll { get; }
        public Func<Transform3D, Vector3, SpatialQueryFilter, IReadOnlyList<IColliderComponent3D>> OverlapBox { get; }
        public Func<Vector3, float, SpatialQueryFilter, IReadOnlyList<IColliderComponent3D>> OverlapSphere { get; }
        public Func<Vector3, Vector3, float, SpatialQueryFilter, IReadOnlyList<IColliderComponent3D>>
            OverlapCapsule { get; }
        public Func<Action<AgencyCollisionNotification3D>, Action> Subscribe { get; }
        public Action Release { get; }


        public CollisionAgencyBindings3D(
            Func<bool> isValid,
            Func<Vector3, Vector3, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit3D>> raycastAll,
            Func<Transform3D, Vector3, SpatialQueryFilter, IReadOnlyList<IColliderComponent3D>> overlapBox,
            Func<Vector3, float, SpatialQueryFilter, IReadOnlyList<IColliderComponent3D>> overlapSphere,
            Func<Vector3, Vector3, float, SpatialQueryFilter, IReadOnlyList<IColliderComponent3D>> overlapCapsule,
            Func<Action<AgencyCollisionNotification3D>, Action> subscribe,
            CollisionAgencyWorldBindings3D world,
            Action release = null)
        {
            World = SpatialValidation.Required(world, nameof(world));
            IsValid = SpatialValidation.Required(isValid, nameof(isValid));
            RaycastAll = SpatialValidation.Required(raycastAll, nameof(raycastAll));
            OverlapBox = SpatialValidation.Required(overlapBox, nameof(overlapBox));
            OverlapSphere = SpatialValidation.Required(overlapSphere, nameof(overlapSphere));
            OverlapCapsule = SpatialValidation.Required(overlapCapsule, nameof(overlapCapsule));
            Subscribe = SpatialValidation.Required(subscribe, nameof(subscribe));
            Release = release;
        }
    }
}
