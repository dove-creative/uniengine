using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderBindings2D : ColliderBindings
    {
        public SpatialProperty<Transform2D> Pose { get; }


        public ColliderBindings2D(
            SpatialProperty<Transform2D> pose,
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
