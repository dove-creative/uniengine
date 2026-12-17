using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class BoxCollider3D : ColliderHandle3D
    {
        // Front
        public Vector3 Size
        {
            get => ReadValue(_size);
            set
            {
                RequireMutable();
                SpatialValidation.Size(value, nameof(value));
                WriteValue(_size, value);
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

        // Internal
        private readonly ColliderValue<Vector3> _size;
        private readonly ColliderValue<Vector3> _center;


        // Content
        public BoxCollider3D(
            CollisionSpace<Vector3> space,
            object subject,
            ColliderCallbacks<Vector3> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks)
        {
            _size = AddValue<Vector3>();
            _center = AddValue<Vector3>();
        }

        internal override bool Accepts(ColliderBindings bindings) => bindings is BoxColliderBindings3D;
        internal override void Bind(ColliderBindings bindings)
        {
            base.Bind(bindings);
            var shape = (BoxColliderBindings3D)bindings;
            _size.Binding = shape.Size;
            _center.Binding = shape.Center;
        }

        // Reserves the values the space creates the object from.
        internal void Reserve(Transform3D pose, Vector3 size)
        {
            ReservePose(pose);
            _size.Reserve(size);
            _center.Reserve(Vector3.Zero);
        }

        internal IColliderObject3D Create(CollisionAgencyWorldBindings3D world)
        {
            var created = world.CreateBox(TakePose(), _size.Take());
            if (_center.IsReserved && _center.Reserved == Vector3.Zero) _center.Clear();
            return created;
        }
    }
}
