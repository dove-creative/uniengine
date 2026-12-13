using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CircleCollider2D : ColliderHandle2D
    {
        // Front
        public float Radius
        {
            get { ThrowIfInvalid(); return ReadBinding(_radius.Read); }
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Nonnegative(value, nameof(value));
                WriteBinding(() => _radius.Write(value));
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
        private SpatialProperty<float> _radius;
        private SpatialProperty<Vector2> _offset;


        // Content
        public CircleCollider2D(
            CollisionSpace<Vector2> space,
            IColliderObject2D colliderObject,
            SpatialProperty<float> radius,
            SpatialProperty<Vector2> offset,
            object subject, ColliderCallbacks<Vector2> callbacks = null,
            uint layers = 1U, uint masks = uint.MaxValue)
            : base(space, ValidateColliderObject(colliderObject, radius, offset), subject, callbacks, layers, masks)
        {
            _radius = radius;
            _offset = offset;
        }

        private static IColliderObject2D ValidateColliderObject(
            IColliderObject2D colliderObject,
            SpatialProperty<float> radius,
            SpatialProperty<Vector2> offset)
        {
            SpatialValidation.Required(radius, nameof(radius));
            SpatialValidation.Required(offset, nameof(offset));
            return SpatialValidation.Required(colliderObject, nameof(colliderObject));
        }

        protected override void OnDispose()
        {
            _radius = null;
            _offset = null;
            base.OnDispose();
        }
    }
}
