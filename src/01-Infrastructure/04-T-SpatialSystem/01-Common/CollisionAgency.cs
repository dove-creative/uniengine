using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ICollisionAgency<P> : IDisposable
    {
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;
        SpatialSimulationMode SimulationMode { get; }
        CollisionAgencyBindings<P> Bindings { get; }
        IReadOnlyCollection<IColliderObject<P>> ColliderObjects { get; }
        void Connect();
        void CancelConnection();
        void Register(IColliderObject<P> colliderObject);
        void Unregister(IColliderObject<P> colliderObject);
        void Advance(float deltaTime);
    }

    public interface ICollisionSpaceInitializer<P>
    {
        void InitializeSpace(CollisionSpace<P> space);
    }

    public class CollisionAgency<P> : SpatialHandle, ICollisionAgency<P>
    {
        public SpatialSimulationMode SimulationMode { get; }
        public CollisionAgencyBindings<P> Bindings { get; }
        public IReadOnlyCollection<IColliderObject<P>> ColliderObjects
            => new List<IColliderObject<P>>(_colliderObjects).AsReadOnly();
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        protected virtual ICollisionAgency<P> ColliderObjectOwner => this;
        private readonly HashSet<IColliderObject<P>> _colliderObjects = new();
        private bool _connected;


        public CollisionAgency(CollisionAgencyBindings<P> bindings,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.Manual)
            : base(SpatialValidation.Required(bindings, nameof(bindings)).IsValid, bindings.Release)
        {
            SpatialValidation.EnumValue(simulationMode, nameof(simulationMode));
            Bindings = bindings;
            SimulationMode = simulationMode;
        }

        public void Connect()
        {
            ThrowIfInvalid();
            if (_connected) throw new InvalidOperationException("An agency can be connected to only one space.");
            _connected = true;
        }

        public void CancelConnection() => _connected = false;
        public void Register(IColliderObject<P> colliderObject)
        {
            ThrowIfInvalid();
            if (colliderObject == null || !ReferenceEquals(colliderObject.Agency, ColliderObjectOwner))
                throw new ArgumentException("The collider object must belong to this agency.", nameof(colliderObject));
            if (!_colliderObjects.Add(colliderObject))
                throw new InvalidOperationException("The collider object is already registered.");
        }
        public void Unregister(IColliderObject<P> colliderObject) => _colliderObjects.Remove(colliderObject);

        public void Advance(float deltaTime)
        {
            ThrowIfInvalid();
            PrepareUpdate();
            if (SimulationMode == SpatialSimulationMode.Manual) Bindings.Update(deltaTime);
        }

        protected virtual void PrepareUpdate() { }

        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            var colliderObjects = new List<IColliderObject<P>>(_colliderObjects);
            _colliderObjects.Clear();
            foreach (var colliderObject in colliderObjects) SpatialDispatch.Run(colliderObject.Dispose, errors);
        }
    }

    public readonly struct AgencyRaycastHit<P>
    {
        public IColliderObject<P> Collider { get; }
        public P Point { get; }
        public P Normal { get; }
        public float Distance { get; }

        public AgencyRaycastHit(IColliderObject<P> collider, P point, P normal, float distance)
        {
            Collider = collider ?? throw new ArgumentNullException(nameof(collider));
            SpatialVector<P>.Validate(point, nameof(point));
            SpatialVector<P>.Validate(normal, nameof(normal));
            SpatialValidation.Nonnegative(distance, nameof(distance));
            Point = point;
            Normal = normal;
            Distance = distance;
        }
    }

    public readonly struct AgencyCollisionNotification<P>
    {
        public IColliderObject<P> First { get; }
        public IColliderObject<P> Second { get; }
        public bool IsTrigger { get; }
        public CollisionPhase Phase { get; }
        public long RelationshipId { get; }
        public IReadOnlyList<ContactPoint<P>> ContactPoints { get; }

        public AgencyCollisionNotification(IColliderObject<P> first, IColliderObject<P> second,
            bool isTrigger, CollisionPhase phase, long relationshipId,
                IReadOnlyList<ContactPoint<P>> contactPoints = null)
        {
            First = first ?? throw new ArgumentNullException(nameof(first));
            Second = second ?? throw new ArgumentNullException(nameof(second));
            if (ReferenceEquals(first, second))
                throw new ArgumentException("A pair requires distinct collider objects.");
            if (relationshipId <= 0) throw new ArgumentOutOfRangeException(nameof(relationshipId));
            SpatialValidation.EnumValue(phase, nameof(phase));
            IsTrigger = isTrigger;
            Phase = phase;
            RelationshipId = relationshipId;
            ContactPoints = isTrigger || contactPoints == null
                ? Array.Empty<ContactPoint<P>>() : new List<ContactPoint<P>>(contactPoints).AsReadOnly();
        }
    }
}
