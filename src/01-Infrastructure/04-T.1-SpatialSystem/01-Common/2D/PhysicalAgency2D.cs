using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // An agency whose update advances physics and moves rigidbodies.
    public interface IPhysicalAgency2D : ICollisionAgency2D
    {
        PhysicalAgencyBindings2D Physics { get; }
        IReadOnlyCollection<IRigidbodyObject2D> RigidbodyObjects { get; }

        void Register(IRigidbodyObject2D rigidbodyObject);
        void Unregister(IRigidbodyObject2D rigidbodyObject);
    }

    public class PhysicalAgencyBindings2D
    {
        public SpatialProperty<Vector2> Gravity { get; }
        public Func<Transform2D, BodyType2D, IRigidbodyObject2D> CreateBody { get; }
        public Func<IColliderObject2D, SpatialProperty<float>> Friction { get; }


        public PhysicalAgencyBindings2D(
            SpatialProperty<Vector2> gravity,
            Func<Transform2D, BodyType2D, IRigidbodyObject2D> createBody,
            Func<IColliderObject2D, SpatialProperty<float>> friction)
        {
            Gravity = SpatialValidation.Required(gravity, nameof(gravity));
            CreateBody = SpatialValidation.Required(createBody, nameof(createBody));
            Friction = SpatialValidation.Required(friction, nameof(friction));
        }
    }

    public class PhysicalAgency2D : CollisionAgency2D, IPhysicalAgency2D
    {
        // Front
        public PhysicalAgencyBindings2D Physics { get; }
        public IReadOnlyCollection<IRigidbodyObject2D> RigidbodyObjects =>
            new List<IRigidbodyObject2D>(_rigidbodyObjects).AsReadOnly();

        // Internal
        private readonly HashSet<IRigidbodyObject2D> _rigidbodyObjects = new();


        // Content
        public PhysicalAgency2D(CollisionAgencyBindings2D bindings, PhysicalAgencyBindings2D physics,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.Manual)
            : base(bindings, simulationMode) =>
            Physics = SpatialValidation.Required(physics, nameof(physics));

        public void Register(IRigidbodyObject2D rigidbodyObject)
        {
            ThrowIfInvalid();
            if (rigidbodyObject == null || !ReferenceEquals(rigidbodyObject.Agency, this))
            {
                throw new ArgumentException("The rigidbody object must belong to this agency.",
                    nameof(rigidbodyObject));
            }
            if (!_rigidbodyObjects.Add(rigidbodyObject))
                throw new InvalidOperationException("The rigidbody object is already registered.");
        }

        public void Unregister(IRigidbodyObject2D rigidbodyObject) => _rigidbodyObjects.Remove(rigidbodyObject);

        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            base.CollectChildren(errors, callbacks);
            var rigidbodyObjects = new List<IRigidbodyObject2D>(_rigidbodyObjects);
            _rigidbodyObjects.Clear();
            foreach (var rigidbodyObject in rigidbodyObjects) SpatialDispatch.Run(rigidbodyObject.Dispose, errors);
        }
    }
}
