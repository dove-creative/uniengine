using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ICollisionAgency3D : IDisposable
    {
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;
        SpatialSimulationMode SimulationMode { get; }
        CollisionAgencyBindings3D Bindings { get; }
        IReadOnlyCollection<IColliderComponent3D> Components { get; }
        void Connect();
        void CancelConnection();
        void Register(IColliderComponent3D component);
        void Unregister(IColliderComponent3D component);
        void Advance(float deltaTime);
    }

    public class CollisionAgency3D : SpatialHandle, ICollisionAgency3D
    {
        public SpatialSimulationMode SimulationMode { get; }
        public CollisionAgencyBindings3D Bindings { get; }
        public IReadOnlyCollection<IColliderComponent3D> Components
            => new List<IColliderComponent3D>(_components).AsReadOnly();
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        private readonly HashSet<IColliderComponent3D> _components = new();
        private bool _connected;


        public CollisionAgency3D(CollisionAgencyBindings3D bindings,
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
        public void Register(IColliderComponent3D component)
        {
            ThrowIfInvalid();
            if (component == null || !ReferenceEquals(component.Agency, this))
                throw new ArgumentException("The component must belong to this agency.", nameof(component));
            if (!_components.Add(component))
                throw new InvalidOperationException("The component is already registered.");
        }
        public void Unregister(IColliderComponent3D component) => _components.Remove(component);

        public void Advance(float deltaTime)
        {
            ThrowIfInvalid();
            PrepareUpdate();
            if (SimulationMode == SpatialSimulationMode.Manual) Bindings.World.Update(deltaTime);
        }

        protected virtual void PrepareUpdate() { }

        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            var components = new List<IColliderComponent3D>(_components);
            _components.Clear();
            foreach (var component in components) SpatialDispatch.Run(component.Dispose, errors);
        }
    }

    public readonly struct AgencyRaycastHit3D
    {
        public IColliderComponent3D Collider { get; }
        public Vector3 Point { get; }
        public Vector3 Normal { get; }
        public float Distance { get; }

        public AgencyRaycastHit3D(IColliderComponent3D collider, Vector3 point, Vector3 normal, float distance)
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

    public readonly struct AgencyCollisionNotification3D
    {
        public IColliderComponent3D First { get; }
        public IColliderComponent3D Second { get; }
        public bool IsTrigger { get; }
        public CollisionPhase Phase { get; }
        public long RelationshipId { get; }
        public IReadOnlyList<ContactPoint3D> ContactPoints { get; }

        public AgencyCollisionNotification3D(IColliderComponent3D first, IColliderComponent3D second,
            bool isTrigger, CollisionPhase phase, long relationshipId,
                IReadOnlyList<ContactPoint3D> contactPoints = null)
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
                ? Array.Empty<ContactPoint3D>() : new List<ContactPoint3D>(contactPoints).AsReadOnly();
        }
    }
}
