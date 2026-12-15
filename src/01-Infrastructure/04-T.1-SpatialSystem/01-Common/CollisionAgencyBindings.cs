using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyBindings<TPosition>
    {
        public Func<bool> IsValid { get; }
        public Func<TPosition, TPosition, float, SpatialQueryFilter,
            IReadOnlyList<AgencyRaycastHit<TPosition>>> RaycastAll { get; }
        public Func<Action<AgencyCollisionNotification<TPosition>>, Action> Subscribe { get; }
        public Action<float> Update { get; }
        public Action Release { get; }


        public CollisionAgencyBindings(
            Func<bool> isValid,
            Func<TPosition, TPosition, float, SpatialQueryFilter,
                IReadOnlyList<AgencyRaycastHit<TPosition>>> raycastAll,
            Func<Action<AgencyCollisionNotification<TPosition>>, Action> subscribe,
            Action<float> update,
            Action release = null)
        {
            IsValid = SpatialValidation.Required(isValid, nameof(isValid));
            RaycastAll = SpatialValidation.Required(raycastAll, nameof(raycastAll));
            Subscribe = SpatialValidation.Required(subscribe, nameof(subscribe));
            Update = SpatialValidation.Required(update, nameof(update));
            Release = release;
        }

        // A 3D screen position is a ray; 2D bindings answer a screen position with a point query.
        internal virtual IReadOnlyList<AgencyRaycastHit<TPosition>> QueryScreen(
            ScreenProjection<TPosition> projection, SpatialQueryFilter filter) => projection.IsRay
            ? RaycastAll(projection.Origin, projection.Direction, projection.MaxDistance, filter)
            : throw new NotSupportedException("A screen point requires 2D agency bindings.");

        internal virtual IColliderObject<TPosition> CreateBoundaryBox(TPosition center, TPosition size) =>
            throw new NotSupportedException("Physical bounds require box creation bindings.");
    }
}
