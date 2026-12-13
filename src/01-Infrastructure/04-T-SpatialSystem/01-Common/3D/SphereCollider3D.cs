using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class SphereCollider3D : ColliderHandle3D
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
        public Vector3 Center
        {
            get { ThrowIfInvalid(); return ReadBinding(_center.Read); }
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Vector(value, nameof(value));
                WriteBinding(() => _center.Write(value));
            }
        }

        // Internal
        private SpatialProperty<float> _radius;
        private SpatialProperty<Vector3> _center;


        // Content
        public SphereCollider3D(
            CollisionSpace<Vector3> space,
            IColliderObject3D colliderObject,
            SpatialProperty<float> radius,
            SpatialProperty<Vector3> center,
            object subject, ColliderCallbacks<Vector3> callbacks = null,
            uint layers = 1U, uint masks = uint.MaxValue)
            : base(space, ValidateColliderObject(colliderObject, radius, center), subject, callbacks, layers, masks)
        {
            _radius = radius;
            _center = center;
        }

        private static IColliderObject3D ValidateColliderObject(
            IColliderObject3D colliderObject,
            SpatialProperty<float> radius,
            SpatialProperty<Vector3> center)
        {
            SpatialValidation.Required(radius, nameof(radius));
            SpatialValidation.Required(center, nameof(center));
            return SpatialValidation.Required(colliderObject, nameof(colliderObject));
        }

        protected override void OnDispose()
        {
            _radius = null;
            _center = null;
            base.OnDispose();
        }
    }
}
