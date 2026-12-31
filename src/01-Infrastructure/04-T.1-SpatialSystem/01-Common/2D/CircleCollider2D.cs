using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CircleCollider2D : ColliderHandle2D
    {
        // Front
        public float Radius
        {
            get => ReadValue(_radius);
            set
            {
                RequireMutable();
                SpatialValidation.Nonnegative(value, nameof(value));
                WriteValue(_radius, value);
            }
        }
        public Vector2 Offset
        {
            get => ReadValue(_offset);
            set
            {
                RequireMutable();
                SpatialValidation.Vector(value, nameof(value));
                WriteValue(_offset, value);
            }
        }

        // Internal
        private readonly ColliderValue<float> _radius;
        private readonly ColliderValue<Vector2> _offset;


        // Content
        public CircleCollider2D(
            CollisionSpace<Vector2> space,
            object subject,
            ColliderCallbacks<Vector2> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks)
        {
            _radius = AddValue<float>();
            _offset = AddValue<Vector2>();
        }

        internal override bool Accepts(ColliderBindings bindings) => bindings is CircleColliderBindings2D;
        internal override void Bind(ColliderBindings bindings)
        {
            base.Bind(bindings);
            var shape = (CircleColliderBindings2D)bindings;
            _radius.Binding = shape.Radius;
            _offset.Binding = shape.Offset;
        }

        // Reserves the values the space creates the object from.
        internal void Reserve(Transform2D pose, float radius)
        {
            ReservePose(pose);
            _radius.Reserve(radius);
            _offset.Reserve(Vector2.Zero);
        }

        internal IColliderObject2D Create(CollisionAgencyWorldBindings2D world)
        {
            var created = AttachedRigidbody == null
                ? world.CreateCircle(TakePose(), _radius.Take())
                : AttachedRigidbody.RequireBindings().CreateCircle(_radius.Take());
            if (_offset.IsReserved && _offset.Reserved == Vector2.Zero) _offset.Clear();
            return created;
        }
    }
}
