using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderHandle3D : ColliderHandle<Vector3>
    {
        // Front
        public Transform3D Pose
        {
            get => ReadValue(_pose);
            set
            {
                RequireMutable();
                SpatialValidation.Pose(value, nameof(value));
                WriteValue(_pose, value);
            }
        }

        // Internal
        private readonly ColliderValue<Transform3D> _pose;


        // Content
        public ColliderHandle3D(
            CollisionSpace<Vector3> space,
            object subject,
            ColliderCallbacks<Vector3> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks) => _pose = AddValue<Transform3D>();

        internal override bool Accepts(ColliderBindings bindings) => bindings is ColliderBindings3D;
        internal override void Bind(ColliderBindings bindings) => _pose.Binding = ((ColliderBindings3D)bindings).Pose;

        internal void ReservePose(Transform3D pose) => _pose.Reserve(pose);
        internal Transform3D TakePose() => _pose.Take();
    }
}
