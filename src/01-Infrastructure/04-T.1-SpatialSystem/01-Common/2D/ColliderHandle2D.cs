using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderHandle2D : ColliderHandle<Vector2>
    {
        // Front
        public Transform2D Pose
        {
            get => ReadValue(_pose);
            set
            {
                RequireMutable();
                SpatialValidation.Pose(value, nameof(value));
                WriteValue(_pose, value);
            }
        }
        // Only decides which of the overlapping colliders a query finds first; the smaller one is in front.
        public float Z
        {
            get { ThrowIfInvalid(); return _z; }
            set
            {
                RequireMutable();
                SpatialValidation.Finite(value, nameof(value));
                _z = value;
            }
        }

        // Internal
        internal override float QueryZ => _z;
        private readonly ColliderValue<Transform2D> _pose;
        private float _z;


        // Content
        public ColliderHandle2D(
            CollisionSpace<Vector2> space,
            object subject,
            ColliderCallbacks<Vector2> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks) => _pose = AddValue<Transform2D>();

        internal override bool Accepts(ColliderBindings bindings) => bindings is ColliderBindings2D;
        internal override void Bind(ColliderBindings bindings) => _pose.Binding = ((ColliderBindings2D)bindings).Pose;

        internal void ReservePose(Transform2D pose) => _pose.Reserve(pose);
        internal Transform2D TakePose() => _pose.Take();
    }
}
