using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyBindings3D : CollisionAgencyBindings<Vector3>
    {
        public CollisionAgencyWorldBindings3D World { get; }
        public Func<Transform3D, Vector3, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector3>>> OverlapBox { get; }
        public Func<Vector3, float, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector3>>> OverlapSphere { get; }
        public Func<Vector3, Vector3, float, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector3>>>
            OverlapCapsule { get; }


        public CollisionAgencyBindings3D(
            Func<bool> isValid,
            Func<Vector3, Vector3, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit<Vector3>>> raycastAll,
            Func<Vector3, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector3>>> overlapPoint,
            Func<Transform3D, Vector3, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector3>>> overlapBox,
            Func<Vector3, float, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector3>>> overlapSphere,
            Func<Vector3, Vector3, float, SpatialQueryFilter,
                IReadOnlyList<IColliderObject<Vector3>>> overlapCapsule,
            Func<Action<AgencyCollisionNotification<Vector3>>, Action> subscribe,
            CollisionAgencyWorldBindings3D world,
            Action release = null)
            : base(isValid, raycastAll, overlapPoint, subscribe,
                SpatialValidation.Required(world, nameof(world)).Update, release)
        {
            World = SpatialValidation.Required(world, nameof(world));
            OverlapBox = SpatialValidation.Required(overlapBox, nameof(overlapBox));
            OverlapSphere = SpatialValidation.Required(overlapSphere, nameof(overlapSphere));
            OverlapCapsule = SpatialValidation.Required(overlapCapsule, nameof(overlapCapsule));
        }

        internal override IColliderObject<Vector3> CreateBoundaryBox(Vector3 center, Vector3 size) =>
            World.CreateBox(new Transform3D(center, Quaternion.Identity), size);
    }
}
