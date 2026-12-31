using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // A collision space whose update also advances physics by exactly one step of the given time.
    public class PhysicalSpace2D : CollisionSpace2D
    {
        // Front
        public new IPhysicalAgency2D Agency => (IPhysicalAgency2D)base.Agency;
        public IReadOnlyList<RigidbodyHandle2D> Rigidbodies => _rigidbodies.ToArray();
        public Vector2 Gravity
        {
            get { ThrowIfInvalid(); return _gravity; }
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Vector(value, nameof(value));
                if (Agency != null) Agency.Physics.Gravity.Write(value);
                _gravity = value;
            }
        }

        // Internal
        private readonly List<RigidbodyHandle2D> _rigidbodies = new();
        private Vector2 _gravity = new(0f, -9.81f);
        private bool _gravityApplied;


        // Content --------------------
        // Construction
        protected override void ValidateAgency(ICollisionAgency<Vector2> agency)
        {
            if (!(agency is IPhysicalAgency2D))
                throw new ArgumentException("A 2D physical space requires a 2D physical agency.", nameof(agency));
        }

        // Rigidbodies
        public RigidbodyHandle2D CreateBody(object subject, BodyType2D bodyType = BodyType2D.Dynamic,
            Transform2D? pose = null)
        {
            SpatialValidation.Required(subject, nameof(subject));
            SpatialValidation.EnumValue(bodyType, nameof(bodyType));
            var body = new RigidbodyHandle2D(this, subject, bodyType, CreationPose(pose));
            _rigidbodies.Add(body);
            if (Agency == null) return body;

            try { body.CreateObject(Agency); }
            catch
            {
                body.Discard();
                throw;
            }

            return body;
        }

        internal void Remove(RigidbodyHandle2D body) => _rigidbodies.Remove(body);

        // Creates what was reserved before the connection, so that reserved colliders find their bodies.
        private protected override void CreateReservedBodies()
        {
            if (!_gravityApplied)
            {
                _gravityApplied = true;
                Agency.Physics.Gravity.Write(_gravity);
            }

            foreach (var body in _rigidbodies.ToArray())
            {
                if (Agency == null) return;
                if (!body.NeedsObject) continue;

                try { body.CreateObject(Agency); }
                catch (Exception exception) when (!SpatialDispatch.IsPropagating(exception)) { body.Fail(exception); }
            }
        }

        private protected override void DisconnectBodies(List<Exception> errors)
        {
            foreach (var body in _rigidbodies.ToArray()) SpatialDispatch.Run(body.DisconnectObject, errors);
        }

        internal SpatialProperty<float> FrictionOf(IColliderObject<Vector2> colliderObject) =>
            Agency.Physics.Friction((IColliderObject2D)colliderObject);

        // Move
        internal MoveResult2D CastMove(RigidbodyHandle2D body, Vector2 translation)
        {
            var bindings = PrepareCast(body);
            if (bindings == null || translation == Vector2.Zero) return MoveResult2D.Free;
            return Resolve(bindings.CastMove(translation, ContactMargin));
        }

        internal MoveResult2D CastRotate(RigidbodyHandle2D body, float degrees)
        {
            var bindings = PrepareCast(body);
            if (bindings == null || degrees == 0f) return MoveResult2D.Free;
            return Resolve(bindings.CastRotate(degrees, ContactMargin));
        }

        private RigidbodyBindings2D PrepareCast(RigidbodyHandle2D body)
        {
            if (!body.IsConnected) return null;

            ApplyInitialFilters();
            return body.RigidbodyObject?.Bindings;
        }

        // Update
        private protected override void ApplyBodySettings()
        {
            foreach (var body in _rigidbodies.ToArray()) body.ApplySettings();
        }

        // Disposal
        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            base.CollectChildren(errors, callbacks);
            foreach (var body in _rigidbodies.ToArray()) body.Detach(errors, callbacks);
            _rigidbodies.Clear();
        }
    }
}
