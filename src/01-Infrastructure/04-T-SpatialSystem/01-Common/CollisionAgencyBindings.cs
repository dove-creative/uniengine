using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyBindings<P>
    {
        public Func<bool> IsValid { get; }
        public Func<P, P, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit<P>>> RaycastAll { get; }
        public Func<Action<AgencyCollisionNotification<P>>, Action> Subscribe { get; }
        public Action<float> Update { get; }
        public Action Release { get; }


        public CollisionAgencyBindings(
            Func<bool> isValid,
            Func<P, P, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit<P>>> raycastAll,
            Func<Action<AgencyCollisionNotification<P>>, Action> subscribe,
            Action<float> update,
            Action release = null)
        {
            IsValid = SpatialValidation.Required(isValid, nameof(isValid));
            RaycastAll = SpatialValidation.Required(raycastAll, nameof(raycastAll));
            Subscribe = SpatialValidation.Required(subscribe, nameof(subscribe));
            Update = SpatialValidation.Required(update, nameof(update));
            Release = release;
        }

        internal virtual IColliderObject<P> CreateBoundaryBox(P center, P size) =>
            throw new NotSupportedException("Physical bounds require box creation bindings.");
    }
}
