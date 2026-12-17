using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class SphereCollider3D : ColliderHandle3D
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
        private readonly ColliderValue<float> _radius;
        private readonly ColliderValue<Vector3> _center;


        // Content
        public SphereCollider3D(
            CollisionSpace<Vector3> space,
            object subject,
            ColliderCallbacks<Vector3> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks)
        {
            _radius = AddValue<float>();
            _center = AddValue<Vector3>();
        }

        internal override bool Accepts(ColliderBindings bindings) => bindings is SphereColliderBindings3D;
        internal override void Bind(ColliderBindings bindings)
        {
            base.Bind(bindings);
            var shape = (SphereColliderBindings3D)bindings;
            _radius.Binding = shape.Radius;
            _center.Binding = shape.Center;
        }

        // Reserves the values the space creates the object from.
        internal void Reserve(Transform3D pose, float radius)
        {
            ReservePose(pose);
            _radius.Reserve(radius);
            _center.Reserve(Vector3.Zero);
        }

        internal IColliderObject3D Create(CollisionAgencyWorldBindings3D world)
        {
            var created = world.CreateSphere(TakePose(), _radius.Take());
            if (_center.IsReserved && _center.Reserved == Vector3.Zero) _center.Clear();
            return created;
        }
    }
}
