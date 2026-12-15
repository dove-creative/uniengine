using System;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyWorldBindings2D
    {
        public Action<float> Update { get; }
        public Func<Transform2D, Vector2, IColliderObject2D> CreateBox { get; }
        public Func<Transform2D, float, IColliderObject2D> CreateCircle { get; }
        public Func<Transform2D, Vector2, CapsuleDirection2D, IColliderObject2D> CreateCapsule { get; }


        public CollisionAgencyWorldBindings2D(
            Action<float> update,
            Func<Transform2D, Vector2, IColliderObject2D> createBox,
            Func<Transform2D, float, IColliderObject2D> createCircle,
            Func<Transform2D, Vector2, CapsuleDirection2D, IColliderObject2D> createCapsule)
        {
            Update = SpatialValidation.Required(update, nameof(update));
            CreateBox = SpatialValidation.Required(createBox, nameof(createBox));
            CreateCircle = SpatialValidation.Required(createCircle, nameof(createCircle));
            CreateCapsule = SpatialValidation.Required(createCapsule, nameof(createCapsule));
        }
    }

}
