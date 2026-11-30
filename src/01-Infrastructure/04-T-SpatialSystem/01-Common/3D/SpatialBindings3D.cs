using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderBindings3D : ColliderBindings
    {
        public SpatialProperty<Transform3D> Pose { get; }


        public ColliderBindings3D(
            SpatialProperty<Transform3D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(enabled, isTrigger, isValid, setFilter, release, isActive, prepare) =>
            Pose = SpatialValidation.Required(pose, nameof(pose));
    }
}
