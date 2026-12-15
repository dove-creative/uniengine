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

    public class BoxColliderBindings3D : ColliderBindings3D
    {
        public SpatialProperty<Vector3> Size { get; }
        public SpatialProperty<Vector3> Center { get; }


        public BoxColliderBindings3D(
            SpatialProperty<Vector3> size,
            SpatialProperty<Vector3> center,
            SpatialProperty<Transform3D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(pose, enabled, isTrigger, isValid, setFilter, release, isActive, prepare)
        {
            Size = SpatialValidation.Required(size, nameof(size));
            Center = SpatialValidation.Required(center, nameof(center));
        }
    }

    public class SphereColliderBindings3D : ColliderBindings3D
    {
        public SpatialProperty<float> Radius { get; }
        public SpatialProperty<Vector3> Center { get; }


        public SphereColliderBindings3D(
            SpatialProperty<float> radius,
            SpatialProperty<Vector3> center,
            SpatialProperty<Transform3D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(pose, enabled, isTrigger, isValid, setFilter, release, isActive, prepare)
        {
            Radius = SpatialValidation.Required(radius, nameof(radius));
            Center = SpatialValidation.Required(center, nameof(center));
        }
    }

    public class CapsuleColliderBindings3D : ColliderBindings3D
    {
        public SpatialProperty<float> Radius { get; }
        public SpatialProperty<float> Height { get; }
        public SpatialProperty<Vector3> Center { get; }
        public SpatialProperty<CapsuleDirection3D> Direction { get; }


        public CapsuleColliderBindings3D(
            SpatialProperty<float> radius,
            SpatialProperty<float> height,
            SpatialProperty<Vector3> center,
            SpatialProperty<CapsuleDirection3D> direction,
            SpatialProperty<Transform3D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(pose, enabled, isTrigger, isValid, setFilter, release, isActive, prepare)
        {
            Radius = SpatialValidation.Required(radius, nameof(radius));
            Height = SpatialValidation.Required(height, nameof(height));
            Center = SpatialValidation.Required(center, nameof(center));
            Direction = SpatialValidation.Required(direction, nameof(direction));
        }
    }
}
