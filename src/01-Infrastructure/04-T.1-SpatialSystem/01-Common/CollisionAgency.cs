using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ICollisionAgency<TPosition> : IDisposable
    {
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;
        SpatialSimulationMode SimulationMode { get; }
        CollisionAgencyBindings<TPosition> Bindings { get; }
        IReadOnlyCollection<IColliderObject<TPosition>> ColliderObjects { get; }
        SpatialBoundsRequest<TPosition>? RequestedBounds { get; }
        event Action RequestedBoundsChanged;

        // The connected space; null before the connection and after it ended.
        ICollisionSpace<TPosition> Space { get; }
        void Connect(ICollisionSpace<TPosition> space);
        void Disconnect();
        void CancelConnection();
        void Register(IColliderObject<TPosition> colliderObject);
        void Unregister(IColliderObject<TPosition> colliderObject);
        void Advance(float deltaTime);
    }

    public class CollisionAgency<TPosition> : SpatialHandle, ICollisionAgency<TPosition>
    {
        public SpatialSimulationMode SimulationMode { get; }
        public CollisionAgencyBindings<TPosition> Bindings { get; }
        public IReadOnlyCollection<IColliderObject<TPosition>> ColliderObjects
            => new List<IColliderObject<TPosition>>(_colliderObjects).AsReadOnly();
        public virtual SpatialBoundsRequest<TPosition>? RequestedBounds => null;
        public ICollisionSpace<TPosition> Space { get; private set; }
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        public event Action RequestedBoundsChanged;
        protected virtual ICollisionAgency<TPosition> ColliderObjectOwner => this;
        private readonly HashSet<IColliderObject<TPosition>> _colliderObjects = new();
        private bool _connectedOnce;


        public CollisionAgency(CollisionAgencyBindings<TPosition> bindings,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.Manual)
            : base(SpatialValidation.Required(bindings, nameof(bindings)).IsValid, bindings.Release)
        {
            SpatialValidation.EnumValue(simulationMode, nameof(simulationMode));
            Bindings = bindings;
            SimulationMode = simulationMode;
        }

        public void Connect(ICollisionSpace<TPosition> space)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(space, nameof(space));
            if (_connectedOnce) throw new InvalidOperationException("An agency can be connected to only one space.");
            _connectedOnce = true;
            Space = space;
        }

        // Ends the connection for good; the agency stays with its creator.
        public void Disconnect() => Space = null;

        // Undoes Connect when the space fails to finish the connection, so that the agency can still connect.
        public void CancelConnection()
        {
            Space = null;
            _connectedOnce = false;
        }

        public void Register(IColliderObject<TPosition> colliderObject)
        {
            ThrowIfInvalid();
            if (colliderObject == null || !ReferenceEquals(colliderObject.Agency, ColliderObjectOwner))
                throw new ArgumentException("The collider object must belong to this agency.", nameof(colliderObject));
            if (!_colliderObjects.Add(colliderObject))
                throw new InvalidOperationException("The collider object is already registered.");
        }
        public void Unregister(IColliderObject<TPosition> colliderObject) => _colliderObjects.Remove(colliderObject);

        public void Advance(float deltaTime)
        {
            ThrowIfInvalid();
            PrepareUpdate();
            if (SimulationMode == SpatialSimulationMode.Manual) Bindings.Update(deltaTime);
        }

        protected virtual void PrepareUpdate() { }

        // Lets the connected space read RequestedBounds again.
        protected void NotifyRequestedBoundsChanged() => RequestedBoundsChanged?.Invoke();

        protected override void OnDispose()
        {
            Space = null;
            RequestedBoundsChanged = null;
        }

        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            var colliderObjects = new List<IColliderObject<TPosition>>(_colliderObjects);
            _colliderObjects.Clear();
            foreach (var colliderObject in colliderObjects) SpatialDispatch.Run(colliderObject.Dispose, errors);
        }
    }

    public readonly struct AgencyRaycastHit<TPosition>
    {
        public IColliderObject<TPosition> Collider { get; }
        public TPosition Point { get; }
        public TPosition Normal { get; }
        public float Distance { get; }

        public AgencyRaycastHit(IColliderObject<TPosition> collider, TPosition point, TPosition normal, float distance)
        {
            Collider = collider ?? throw new ArgumentNullException(nameof(collider));
            SpatialVector<TPosition>.Validate(point, nameof(point));
            SpatialVector<TPosition>.Validate(normal, nameof(normal));
            SpatialValidation.Nonnegative(distance, nameof(distance));
            Point = point;
            Normal = normal;
            Distance = distance;
        }
    }

    public readonly struct AgencyCollisionNotification<TPosition>
    {
        public IColliderObject<TPosition> First { get; }
        public IColliderObject<TPosition> Second { get; }
        public bool IsTrigger { get; }
        public CollisionPhase Phase { get; }
        public long RelationshipId { get; }
        public IReadOnlyList<ContactPoint<TPosition>> ContactPoints { get; }

        public AgencyCollisionNotification(IColliderObject<TPosition> first, IColliderObject<TPosition> second,
            bool isTrigger, CollisionPhase phase, long relationshipId,
                IReadOnlyList<ContactPoint<TPosition>> contactPoints = null)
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
                ? Array.Empty<ContactPoint<TPosition>>()
                : new List<ContactPoint<TPosition>>(contactPoints).AsReadOnly();
        }
    }
}
