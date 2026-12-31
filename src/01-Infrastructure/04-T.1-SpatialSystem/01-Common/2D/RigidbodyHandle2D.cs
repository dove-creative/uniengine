using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // One moving body of a domain object. It owns the colliders created from it and moves them together.
    public class RigidbodyHandle2D : SpatialHandle, IRigidbodyHandle2D
    {
        // Front
        public PhysicalSpace2D Space { get; }
        public object Subject { get; }
        public IRigidbodyObject2D RigidbodyObject { get; private set; }
        public bool IsConnected => IsValid && RigidbodyObject != null;
        public IReadOnlyList<ColliderHandle2D> Colliders => _colliders.ToArray();
        public Transform2D Pose
        {
            get => ReadValue(_pose);
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Pose(value, nameof(value));
                WriteValue(_pose, value);
            }
        }
        public Vector2 Position { get => Pose.Position; set => Pose = new Transform2D(value, Pose.Rotation); }
        public BodyType2D BodyType
        {
            get => ReadValue(_bodyType);
            set
            {
                ThrowIfInvalid();
                SpatialValidation.EnumValue(value, nameof(value));
                WriteValue(_bodyType, value);
            }
        }

        // The whole mass of the body, whatever the size of its colliders.
        public float Mass
        {
            get => ReadValue(_mass);
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Positive(value, nameof(value));
                // Engines divide by the mass, so its inverse has to be finite too.
                SpatialValidation.Finite(1f / value, nameof(value));
                WriteValue(_mass, value);
            }
        }
        public float GravityScale
        {
            get => ReadValue(_gravityScale);
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Finite(value, nameof(value));
                WriteValue(_gravityScale, value);
            }
        }
        public bool FreezeRotation
        {
            get => ReadValue(_freezeRotation);
            set { ThrowIfInvalid(); WriteValue(_freezeRotation, value); }
        }

        // Fast bodies never pass through colliders that stay still; this also stops them at moving bodies.
        public bool ContinuousDetection
        {
            get => ReadValue(_continuousDetection);
            set { ThrowIfInvalid(); WriteValue(_continuousDetection, value); }
        }
        public Vector2 LinearVelocity
        {
            get => ReadValue(_linearVelocity);
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Vector(value, nameof(value));
                WriteValue(_linearVelocity, value);
            }
        }

        // Degrees per second.
        public float AngularVelocity
        {
            get => ReadValue(_angularVelocity);
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Finite(value, nameof(value));
                WriteValue(_angularVelocity, value);
            }
        }

        // Takes effect at the next update or refresh, as for a collider.
        public bool Enabled
        {
            get
            {
                ThrowIfInvalid();
                if (_pendingEnabled.HasValue) return _pendingEnabled.Value;

                var bindings = RequireBindings();
                return ReadBinding(bindings.Enabled.Read);
            }
            set { ThrowIfInvalid(); _pendingEnabled = value; }
        }

        // Internal
        protected override bool OwnerValid => Space.IsValid;
        private readonly List<ColliderHandle2D> _colliders = new();
        private readonly List<IColliderValue> _values = new();
        private readonly ColliderValue<Transform2D> _pose;
        private readonly ColliderValue<BodyType2D> _bodyType;
        private readonly ColliderValue<float> _mass;
        private readonly ColliderValue<float> _gravityScale;
        private readonly ColliderValue<bool> _freezeRotation;
        private readonly ColliderValue<bool> _continuousDetection;
        private readonly ColliderValue<Vector2> _linearVelocity;
        private readonly ColliderValue<float> _angularVelocity;
        private RigidbodyBindings2D _bindings;
        private bool _connectedOnce;
        private bool? _pendingEnabled = true;


        // Content --------------------
        // Construction
        internal RigidbodyHandle2D(PhysicalSpace2D space, object subject, BodyType2D bodyType, Transform2D pose)
            : base(() => true)
        {
            Space = space;
            Subject = subject;
            _pose = AddValue(pose);
            _bodyType = AddValue(bodyType);
            _mass = AddValue(1f);
            _gravityScale = AddValue(1f);
            _freezeRotation = AddValue(false);
            _continuousDetection = AddValue(false);
            _linearVelocity = AddValue(Vector2.Zero);
            _angularVelocity = AddValue(0f);
        }

        private ColliderValue<T> AddValue<T>(T value)
        {
            var created = new ColliderValue<T>();
            created.Reserve(value);
            _values.Add(created);
            return created;
        }

        // Colliders
        // The collider keeps this body for its whole life; its Offset or the places of its parts put it on the body.
        public BoxCollider2D CreateBoxCollider(Vector2 size, ColliderCallbacks<Vector2> callbacks = null,
            uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            return Space.CreateBoxCollider(this, Subject, size, default, callbacks, layers, masks);
        }

        public CircleCollider2D CreateCircleCollider(float radius, ColliderCallbacks<Vector2> callbacks = null,
            uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            return Space.CreateCircleCollider(this, Subject, radius, default, callbacks, layers, masks);
        }

        public CapsuleCollider2D CreateCapsuleCollider(Vector2 size,
            CapsuleDirection2D direction = CapsuleDirection2D.Vertical, ColliderCallbacks<Vector2> callbacks = null,
            uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            return Space.CreateCapsuleCollider(this, Subject, size, direction, default, callbacks, layers, masks);
        }

        public CompositeCollider2D CreateCompositeCollider(IEnumerable<CompositePart2D> parts,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            return Space.CreateCompositeCollider(this, Subject, parts, default, callbacks, layers, masks);
        }

        internal void Add(ColliderHandle2D collider) => _colliders.Add(collider);
        internal void Remove(ColliderHandle2D collider) => _colliders.Remove(collider);

        // Connection
        internal bool NeedsObject => !_connectedOnce && !IsDisposed;
        internal RigidbodyBindings2D RequireBindings() => _bindings ?? throw NotConnected();

        internal void CreateObject(IPhysicalAgency2D agency)
        {
            _connectedOnce = true;
            var created = agency.Physics.CreateBody(_pose.Take(), _bodyType.Take());
            if (created == null || !ReferenceEquals(created.Agency, agency))
                throw new InvalidOperationException("The agency created a missing or foreign rigidbody object.");

            created.Connect(this);
            RigidbodyObject = created;
            _bindings = created.Bindings;
            _pose.Binding = _bindings.Pose;
            _bodyType.Binding = _bindings.BodyType;
            _mass.Binding = _bindings.Mass;
            _gravityScale.Binding = _bindings.GravityScale;
            _freezeRotation.Binding = _bindings.FreezeRotation;
            _continuousDetection.Binding = _bindings.ContinuousDetection;
            _linearVelocity.Binding = _bindings.LinearVelocity;
            _angularVelocity.Binding = _bindings.AngularVelocity;
            created.Disposed += DisconnectObject;
            foreach (var value in _values) value.Apply();
        }

        protected override bool CheckValidity()
        {
            var rigidbodyObject = RigidbodyObject;
            if (rigidbodyObject != null && !rigidbodyObject.IsValid) DisconnectObject();
            return true;
        }

        // Ends the connection after its object was lost; the handle stays without it.
        internal void DisconnectObject()
        {
            using var scope = SpatialDispatch.Enter();
            var errors = new List<Exception>();
            if (IsDisposed) return;
            ReleaseObject(errors);
            SpatialDispatch.Complete(errors);
        }

        // A failed binding belongs to the rigidbody object: exclude the object and keep the handle.
        internal override void FailBinding(Exception exception)
        {
            if (RigidbodyObject == null || SpatialDispatch.IsPropagating(exception))
            {
                Fail(exception);
                return;
            }

            using var scope = SpatialDispatch.Enter();
            var errors = new List<Exception>();
            ReleaseObject(errors);
            SpatialDispatch.Report(exception);
            SpatialDispatch.Complete(errors);
        }

        private void ReleaseObject(List<Exception> errors)
        {
            var rigidbodyObject = RigidbodyObject;
            if (rigidbodyObject == null) return;
            RigidbodyObject = null;
            _bindings = null;
            foreach (var value in _values) value.Unbind();

            rigidbodyObject.Disposed -= DisconnectObject;
            SpatialDispatch.Run(rigidbodyObject.Disconnect, errors);
            SpatialDispatch.Run(rigidbodyObject.Dispose, errors);
        }

        // Force
        public void AddForce(Vector2 force, ForceMode2D mode = ForceMode2D.Force)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(force, nameof(force));
            SpatialValidation.EnumValue(mode, nameof(mode));
            var bindings = RequireBindings();
            WriteBinding(() => bindings.AddForce(force, mode));
        }

        public void WakeUp()
        {
            ThrowIfInvalid();
            WriteBinding(RequireBindings().WakeUp);
        }

        // Move
        // Checks how far the body can move before a collider that is not its own blocks it, without moving it.
        public MoveResult2D CastMove(Vector2 translation)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(translation, nameof(translation));
            return Space.CastMove(this, translation);
        }

        // Checks how far the body can turn around its position, counterclockwise for positive degrees.
        public MoveResult2D CastRotate(float degrees)
        {
            ThrowIfInvalid();
            SpatialValidation.Finite(degrees, nameof(degrees));
            return Space.CastRotate(this, degrees);
        }

        // Update
        internal void ApplySettings()
        {
            var bindings = _bindings;
            if (!_pendingEnabled.HasValue || bindings == null) return;

            var enabled = _pendingEnabled.Value;
            if (TryRunBinding(() => bindings.Enabled.Write(enabled))) _pendingEnabled = null;
        }

        // Disposal
        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            foreach (var collider in _colliders.ToArray()) collider.Detach(errors, callbacks);
            _colliders.Clear();
        }

        protected override void OnDispose()
        {
            Space.Remove(this);
            var errors = new List<Exception>();
            ReleaseObject(errors);
            SpatialDispatch.Complete(errors);
        }
    }
}
