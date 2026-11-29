using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ICollisionAgency2D : IDisposable
    {
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;
        SpatialSimulationMode SimulationMode { get; }
        CollisionAgencyBindings2D Bindings { get; }
        IReadOnlyCollection<IColliderComponent2D> Components { get; }
        void Connect();
        void CancelConnection();
        void Register(IColliderComponent2D component);
        void Unregister(IColliderComponent2D component);
        void Advance(float deltaTime);
    }

    public class CollisionAgency2D : SpatialHandle, ICollisionAgency2D
    {
        public SpatialSimulationMode SimulationMode { get; }
        public CollisionAgencyBindings2D Bindings { get; }
        public IReadOnlyCollection<IColliderComponent2D> Components
            => new List<IColliderComponent2D>(_components).AsReadOnly();
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        private readonly HashSet<IColliderComponent2D> _components = new();
        private bool _connected;


        public CollisionAgency2D(CollisionAgencyBindings2D bindings,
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
        public void Register(IColliderComponent2D component)
        {
            ThrowIfInvalid();
            if (component == null || !ReferenceEquals(component.Agency, this))
                throw new ArgumentException("The component must belong to this agency.", nameof(component));
            if (!_components.Add(component))
                throw new InvalidOperationException("The component is already registered.");
        }
        public void Unregister(IColliderComponent2D component) => _components.Remove(component);

        public void Advance(float deltaTime)
        {
            ThrowIfInvalid();
            PrepareUpdate();
            if (SimulationMode == SpatialSimulationMode.Manual) Bindings.World.Update(deltaTime);
        }

        protected virtual void PrepareUpdate() { }

        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            var components = new List<IColliderComponent2D>(_components);
            _components.Clear();
            foreach (var component in components) SpatialDispatch.Run(component.Dispose, errors);
        }
    }

    public readonly struct AgencyRaycastHit2D
    {
        public IColliderComponent2D Collider { get; }
        public Vector2 Point { get; }
        public Vector2 Normal { get; }
        public float Distance { get; }

        public AgencyRaycastHit2D(IColliderComponent2D collider, Vector2 point, Vector2 normal, float distance)
        {
            Collider = collider ?? throw new ArgumentNullException(nameof(collider));
            SpatialValidation.Vector(point, nameof(point));
            SpatialValidation.Vector(normal, nameof(normal));
            SpatialValidation.Nonnegative(distance, nameof(distance));
            Point = point;
            Normal = normal;
            Distance = distance;
        }
    }

    public readonly struct AgencyCollisionNotification2D
    {
        public IColliderComponent2D First { get; }
        public IColliderComponent2D Second { get; }
        public bool IsTrigger { get; }
        public CollisionPhase Phase { get; }
        public long RelationshipId { get; }
        public IReadOnlyList<ContactPoint2D> ContactPoints { get; }

        public AgencyCollisionNotification2D(IColliderComponent2D first, IColliderComponent2D second,
            bool isTrigger, CollisionPhase phase, long relationshipId,
                IReadOnlyList<ContactPoint2D> contactPoints = null)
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
                ? Array.Empty<ContactPoint2D>() : new List<ContactPoint2D>(contactPoints).AsReadOnly();
        }
    }
}
