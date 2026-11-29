using System;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyWorldBindings3D
    {
        public Action<float> Update { get; }
        public Func<Transform3D, Vector3, IColliderComponent3D> CreateBox { get; }
        public Func<Transform3D, float, IColliderComponent3D> CreateSphere { get; }
        public Func<Transform3D, float, float, CapsuleDirection3D, IColliderComponent3D> CreateCapsule { get; }


        public CollisionAgencyWorldBindings3D(
            Action<float> update,
            Func<Transform3D, Vector3, IColliderComponent3D> createBox,
            Func<Transform3D, float, IColliderComponent3D> createSphere,
            Func<Transform3D, float, float, CapsuleDirection3D, IColliderComponent3D> createCapsule)
        {
            Update = SpatialValidation.Required(update, nameof(update));
            CreateBox = SpatialValidation.Required(createBox, nameof(createBox));
            CreateSphere = SpatialValidation.Required(createSphere, nameof(createSphere));
            CreateCapsule = SpatialValidation.Required(createCapsule, nameof(createCapsule));
        }
    }

}
