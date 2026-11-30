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
        IReadOnlyCollection<IColliderComponent<P>> Components { get; }
        void Connect();
        void CancelConnection();
        void Register(IColliderComponent<P> component);
        void Unregister(IColliderComponent<P> component);
        void Advance(float deltaTime);
    }

    public class CollisionAgency<P> : SpatialHandle, ICollisionAgency<P>
    {
        public SpatialSimulationMode SimulationMode { get; }
        public CollisionAgencyBindings<P> Bindings { get; }
        public IReadOnlyCollection<IColliderComponent<P>> Components
            => new List<IColliderComponent<P>>(_components).AsReadOnly();
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        private readonly HashSet<IColliderComponent<P>> _components = new();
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
        public void Register(IColliderComponent<P> component)
        {
            ThrowIfInvalid();
            if (component == null || !ReferenceEquals(component.Agency, this))
                throw new ArgumentException("The component must belong to this agency.", nameof(component));
            if (!_components.Add(component))
                throw new InvalidOperationException("The component is already registered.");
        }
        public void Unregister(IColliderComponent<P> component) => _components.Remove(component);

        public void Advance(float deltaTime)
        {
            ThrowIfInvalid();
            PrepareUpdate();
            if (SimulationMode == SpatialSimulationMode.Manual) Bindings.Update(deltaTime);
        }

        protected virtual void PrepareUpdate() { }

        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            var components = new List<IColliderComponent<P>>(_components);
            _components.Clear();
            foreach (var component in components) SpatialDispatch.Run(component.Dispose, errors);
        }
    }

    public readonly struct AgencyRaycastHit<P>
    {
        public IColliderComponent<P> Collider { get; }
        public P Point { get; }
        public P Normal { get; }
        public float Distance { get; }

        public AgencyRaycastHit(IColliderComponent<P> collider, P point, P normal, float distance)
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
        public IColliderComponent<P> First { get; }
        public IColliderComponent<P> Second { get; }
        public bool IsTrigger { get; }
        public CollisionPhase Phase { get; }
        public long RelationshipId { get; }
        public IReadOnlyList<ContactPoint<P>> ContactPoints { get; }

        public AgencyCollisionNotification(IColliderComponent<P> first, IColliderComponent<P> second,
            bool isTrigger, CollisionPhase phase, long relationshipId,
                IReadOnlyList<ContactPoint<P>> contactPoints = null)
        {
            First = first ?? throw new ArgumentNullException(nameof(first));
            Second = second ?? throw new ArgumentNullException(nameof(second));
            if (ReferenceEquals(first, second)) throw new ArgumentException("A pair requires distinct components.");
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
