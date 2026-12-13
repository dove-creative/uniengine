using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class BoxCollider2D : ColliderHandle2D
    {
        // Front
        public Vector2 Size
        {
            get { ThrowIfInvalid(); return ReadBinding(_size.Read); }
            set
            {
                RequireMutable();
                SpatialValidation.Size(value, nameof(value));
                WriteBinding(() => _size.Write(value));
            }
        }
        public Vector2 Offset
        {
            get { ThrowIfInvalid(); return ReadBinding(_offset.Read); }
            set
            {
                RequireMutable();
                SpatialValidation.Vector(value, nameof(value));
                WriteBinding(() => _offset.Write(value));
            }
        }

        // Internal
        private SpatialProperty<Vector2> _size;
        private SpatialProperty<Vector2> _offset;


        // Content
        public BoxCollider2D(
            CollisionSpace<Vector2> space,
            IColliderObject2D colliderObject,
            SpatialProperty<Vector2> size,
            SpatialProperty<Vector2> offset,
            object subject, ColliderCallbacks<Vector2> callbacks = null,
            uint layers = 1U, uint masks = uint.MaxValue)
            : base(space, ValidateColliderObject(colliderObject, size, offset), subject, callbacks, layers, masks)
        {
            _size = size;
            _offset = offset;
        }

        private static IColliderObject2D ValidateColliderObject(
            IColliderObject2D colliderObject,
            SpatialProperty<Vector2> size,
            SpatialProperty<Vector2> offset)
        {
            SpatialValidation.Required(size, nameof(size));
            SpatialValidation.Required(offset, nameof(offset));
            return SpatialValidation.Required(colliderObject, nameof(colliderObject));
        }

        protected override void OnDispose()
        {
            _size = null;
            _offset = null;
            base.OnDispose();
        }
    }
}
