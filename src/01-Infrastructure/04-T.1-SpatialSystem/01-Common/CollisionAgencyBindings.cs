using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyBindings<TPosition>
    {
        public Func<bool> IsValid { get; }
        public Func<TPosition, TPosition, float, SpatialQueryFilter,
            IReadOnlyList<AgencyRaycastHit<TPosition>>> RaycastAll { get; }
        public Func<TPosition, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<TPosition>>> OverlapPoint { get; }
        public Func<Action<AgencyCollisionNotification<TPosition>>, Action> Subscribe { get; }
        public Action<float> Update { get; }
        public Action Release { get; }


        public CollisionAgencyBindings(
            Func<bool> isValid,
            Func<TPosition, TPosition, float, SpatialQueryFilter,
                IReadOnlyList<AgencyRaycastHit<TPosition>>> raycastAll,
            Func<TPosition, SpatialQueryFilter, IReadOnlyList<IColliderObject<TPosition>>> overlapPoint,
            Func<Action<AgencyCollisionNotification<TPosition>>, Action> subscribe,
            Action<float> update,
            Action release = null)
        {
            IsValid = SpatialValidation.Required(isValid, nameof(isValid));
            RaycastAll = SpatialValidation.Required(raycastAll, nameof(raycastAll));
            OverlapPoint = SpatialValidation.Required(overlapPoint, nameof(overlapPoint));
            Subscribe = SpatialValidation.Required(subscribe, nameof(subscribe));
            Update = SpatialValidation.Required(update, nameof(update));
            Release = release;
        }

        internal virtual IColliderObject<TPosition> CreateBoundaryBox(TPosition center, TPosition size) =>
            throw new NotSupportedException("Physical bounds require box creation bindings.");
    }
}
