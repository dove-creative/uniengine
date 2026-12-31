using System;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderHandle2D : ColliderHandle<Vector2>
    {
        // Front
        public Transform2D Pose
        {
            get => AttachedRigidbody == null ? ReadValue(_pose) : AttachedRigidbody.Pose;
            set
            {
                RequireMutable();
                if (AttachedRigidbody != null)
                    throw new InvalidOperationException("The rigidbody moves its colliders; change its pose instead.");
                SpatialValidation.Pose(value, nameof(value));
                WriteValue(_pose, value);
            }
        }

        // The body this collider was created from; null for a collider that stands alone.
        public RigidbodyHandle2D AttachedRigidbody { get; internal set; }

        // Only a physical space has friction.
        public float Friction
        {
            get { RequirePhysics(); return ReadValue(_friction); }
            set
            {
                RequireMutable();
                RequirePhysics();
                SpatialValidation.Nonnegative(value, nameof(value));
                WriteValue(_friction, value);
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
        private readonly ColliderValue<float> _friction;
        private float _z;


        // Content --------------------
        // Construction
        public ColliderHandle2D(
            CollisionSpace<Vector2> space,
            object subject,
            ColliderCallbacks<Vector2> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks)
        {
            _pose = AddValue<Transform2D>();
            _friction = AddValue<float>();
        }

        private void RequirePhysics()
        {
            ThrowIfInvalid();
            if (!(Space is PhysicalSpace2D))
                throw new NotSupportedException("Friction belongs to colliders of a PhysicalSpace2D.");
        }

        // Move
        // Checks how far this collider can move before another one blocks it, without moving anything.
        public MoveResult2D CastMove(Vector2 translation)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(translation, nameof(translation));
            return Space2D.CastMove(this, translation);
        }

        // Checks how far this collider can turn around its pose, counterclockwise for positive degrees.
        public MoveResult2D CastRotate(float degrees)
        {
            ThrowIfInvalid();
            SpatialValidation.Finite(degrees, nameof(degrees));
            return Space2D.CastRotate(this, degrees);
        }

        private CollisionSpace2D Space2D => Space as CollisionSpace2D
            ?? throw new NotSupportedException("Moves are checked only in a CollisionSpace2D.");

        // Connection
        internal override bool Accepts(ColliderBindings bindings) => bindings is ColliderBindings2D;
        internal override void Bind(ColliderBindings bindings)
        {
            _pose.Binding = ((ColliderBindings2D)bindings).Pose;
            _friction.Binding = (Space as PhysicalSpace2D)?.FrictionOf(ColliderObject);
        }

        internal void ReservePose(Transform2D pose)
        {
            if (AttachedRigidbody == null) _pose.Reserve(pose);
        }

        internal Transform2D TakePose() => _pose.Take();

        // Disposal
        protected override void OnDispose()
        {
            AttachedRigidbody?.Remove(this);
            base.OnDispose();
        }
    }
}
