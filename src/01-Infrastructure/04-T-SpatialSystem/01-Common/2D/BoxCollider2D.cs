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
                ThrowIfInvalid();
                SpatialValidation.Size(value, nameof(value));
                WriteBinding(() => _size.Write(value));
            }
        }
        public Vector2 Offset
        {
            get { ThrowIfInvalid(); return ReadBinding(_offset.Read); }
            set
            {
                ThrowIfInvalid();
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
            IColliderComponent2D component,
            SpatialProperty<Vector2> size,
            SpatialProperty<Vector2> offset,
            object subject, ColliderCallbacks<Vector2> callbacks = null,
            uint layers = 1U, uint masks = uint.MaxValue)
            : base(space, ValidateComponent(component, size, offset), subject, callbacks, layers, masks)
        {
            _size = size;
            _offset = offset;
        }

        private static IColliderComponent2D ValidateComponent(
            IColliderComponent2D component,
            SpatialProperty<Vector2> size,
            SpatialProperty<Vector2> offset)
        {
            SpatialValidation.Required(size, nameof(size));
            SpatialValidation.Required(offset, nameof(offset));
            return SpatialValidation.Required(component, nameof(component));
        }

        protected override void OnDispose()
        {
            _size = null;
            _offset = null;
            base.OnDispose();
        }
    }
}
