using System;
using System.Collections.Generic;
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

        // The pose, the cell size and distinct cells; null when the engine has no tile terrains.
        public Func<Transform2D, Vector2, IReadOnlyList<Vector2Int>, IColliderObject2D> CreateTiles { get; }

        // Null when the engine has no composite colliders.
        public Func<Transform2D, IReadOnlyList<CompositePart2D>, IColliderObject2D> CreateComposite { get; }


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

        public CollisionAgencyWorldBindings2D(
            Action<float> update,
            Func<Transform2D, Vector2, IColliderObject2D> createBox,
            Func<Transform2D, float, IColliderObject2D> createCircle,
            Func<Transform2D, Vector2, CapsuleDirection2D, IColliderObject2D> createCapsule,
            Func<Transform2D, Vector2, IReadOnlyList<Vector2Int>, IColliderObject2D> createTiles,
            Func<Transform2D, IReadOnlyList<CompositePart2D>, IColliderObject2D> createComposite = null)
            : this(update, createBox, createCircle, createCapsule) =>
            (CreateTiles, CreateComposite) = (createTiles, createComposite);
    }

}
