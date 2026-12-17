using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CapsuleCollider3D : ColliderHandle3D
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
        public float Height
        {
            get => ReadValue(_height);
            set
            {
                RequireMutable();
                SpatialValidation.Nonnegative(value, nameof(value));
                WriteValue(_height, value);
            }
        }
        public Vector3 Center
        {
            get => ReadValue(_center);
            set
            {
                RequireMutable();
                SpatialValidation.Vector(value, nameof(value));
                WriteValue(_center, value);
            }
        }
        public CapsuleDirection3D Direction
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
        private readonly ColliderValue<float> _radius;
        private readonly ColliderValue<float> _height;
        private readonly ColliderValue<Vector3> _center;
        private readonly ColliderValue<CapsuleDirection3D> _direction;


        // Content
        public CapsuleCollider3D(
            CollisionSpace<Vector3> space,
            object subject,
            ColliderCallbacks<Vector3> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks)
        {
            _radius = AddValue<float>();
            _height = AddValue<float>();
            _center = AddValue<Vector3>();
            _direction = AddValue<CapsuleDirection3D>();
        }

        internal override bool Accepts(ColliderBindings bindings) => bindings is CapsuleColliderBindings3D;
        internal override void Bind(ColliderBindings bindings)
        {
            base.Bind(bindings);
            var shape = (CapsuleColliderBindings3D)bindings;
            _radius.Binding = shape.Radius;
            _height.Binding = shape.Height;
            _center.Binding = shape.Center;
            _direction.Binding = shape.Direction;
        }

        // Reserves the values the space creates the object from.
        internal void Reserve(Transform3D pose, float radius, float height, CapsuleDirection3D direction)
        {
            ReservePose(pose);
            _radius.Reserve(radius);
            _height.Reserve(height);
            _center.Reserve(Vector3.Zero);
            _direction.Reserve(direction);
        }

        internal IColliderObject3D Create(CollisionAgencyWorldBindings3D world)
        {
            var created = world.CreateCapsule(TakePose(), _radius.Take(), _height.Take(), _direction.Take());
            if (_center.IsReserved && _center.Reserved == Vector3.Zero) _center.Clear();
            return created;
        }
    }
}
