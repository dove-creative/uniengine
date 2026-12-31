using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CapsuleCollider2D : ColliderHandle2D
    {
        // Front
        public Vector2 Size
        {
            get => ReadValue(_size);
            set
            {
                RequireMutable();
                SpatialValidation.Size(value, nameof(value));
                WriteValue(_size, value);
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
        public CapsuleDirection2D Direction
        {
            get => ReadValue(_direction);
            set
            {
                RequireMutable();
                SpatialValidation.EnumValue(value, nameof(value));
                WriteValue(_direction, value);
            }
        }

        // Internal
        private readonly ColliderValue<Vector2> _size;
        private readonly ColliderValue<Vector2> _offset;
        private readonly ColliderValue<CapsuleDirection2D> _direction;


        // Content
        public CapsuleCollider2D(
            CollisionSpace<Vector2> space,
            object subject,
            ColliderCallbacks<Vector2> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks)
        {
            _size = AddValue<Vector2>();
            _offset = AddValue<Vector2>();
            _direction = AddValue<CapsuleDirection2D>();
        }

        internal override bool Accepts(ColliderBindings bindings) => bindings is CapsuleColliderBindings2D;
        internal override void Bind(ColliderBindings bindings)
        {
            base.Bind(bindings);
            var shape = (CapsuleColliderBindings2D)bindings;
            _size.Binding = shape.Size;
            _offset.Binding = shape.Offset;
            _direction.Binding = shape.Direction;
        }

        // Reserves the values the space creates the object from.
        internal void Reserve(Transform2D pose, Vector2 size, CapsuleDirection2D direction)
        {
            ReservePose(pose);
            _size.Reserve(size);
            _offset.Reserve(Vector2.Zero);
            _direction.Reserve(direction);
        }

        internal IColliderObject2D Create(CollisionAgencyWorldBindings2D world)
        {
            var created = AttachedRigidbody == null
                ? world.CreateCapsule(TakePose(), _size.Take(), _direction.Take())
                : AttachedRigidbody.RequireBindings().CreateCapsule(_size.Take(), _direction.Take());
            if (_offset.IsReserved && _offset.Reserved == Vector2.Zero) _offset.Clear();
            return created;
        }
    }
}
