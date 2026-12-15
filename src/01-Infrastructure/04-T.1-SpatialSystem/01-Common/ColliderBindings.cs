using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderBindings
    {
        public SpatialProperty<bool> Enabled { get; }
        public SpatialProperty<bool> IsTrigger { get; }
        public Action<uint, uint> SetFilter { get; }
        public Func<bool> IsValid { get; }
        public Action Release { get; }
        public Func<bool> IsActive { get; }
        public Action Prepare { get; }


        public ColliderBindings(
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
        {
            Enabled = SpatialValidation.Required(enabled, nameof(enabled));
            IsTrigger = SpatialValidation.Required(isTrigger, nameof(isTrigger));
            SetFilter = SpatialValidation.Required(setFilter, nameof(setFilter));
            IsValid = SpatialValidation.Required(isValid, nameof(isValid));
            Release = release;
            IsActive = isActive;
            Prepare = prepare;
        }
    }

}
