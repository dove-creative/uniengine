using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class BoxCollider3D : ColliderHandle3D
    {
        // Front
        public Vector3 Size
        {
            get { ThrowIfInvalid(); return ReadBinding(_size.Read); }
            set
            {
                RequireMutable();
                SpatialValidation.Size(value, nameof(value));
                WriteBinding(() => _size.Write(value));
            }
        }
        public Vector3 Center
        {
            get { ThrowIfInvalid(); return ReadBinding(_center.Read); }
            set
            {
                RequireMutable();
                SpatialValidation.Vector(value, nameof(value));
                WriteBinding(() => _center.Write(value));
            }
        }

        // Internal
        private SpatialProperty<Vector3> _size;
        private SpatialProperty<Vector3> _center;


        // Content
        public BoxCollider3D(
            CollisionSpace<Vector3> space,
            IColliderObject3D colliderObject,
            SpatialProperty<Vector3> size,
            SpatialProperty<Vector3> center,
            object subject, ColliderCallbacks<Vector3> callbacks = null,
            uint layers = 1U, uint masks = uint.MaxValue)
            : base(space, ValidateColliderObject(colliderObject, size, center), subject, callbacks, layers, masks)
        {
            _size = size;
            _center = center;
        }

        private static IColliderObject3D ValidateColliderObject(
            IColliderObject3D colliderObject,
            SpatialProperty<Vector3> size,
            SpatialProperty<Vector3> center)
        {
            SpatialValidation.Required(size, nameof(size));
            SpatialValidation.Required(center, nameof(center));
            return SpatialValidation.Required(colliderObject, nameof(colliderObject));
        }

        protected override void OnDispose()
        {
            _size = null;
            _center = null;
            base.OnDispose();
        }
    }
}
