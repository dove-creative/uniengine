using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderComponent<P> : IDisposable
    {
        ICollisionAgency<P> Agency { get; }
        ColliderBindings Bindings { get; }
        ColliderHandle<P> Handle { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;
        void Connect(ColliderHandle<P> handle);
        ColliderHandle<P> CreateHandle(CollisionSpace<P> space, object subject,
            ColliderCallbacks<P> callbacks, uint layers, uint masks);
    }

    public class ColliderComponent<P> : SpatialHandle, IColliderComponent<P>
    {
        public ICollisionAgency<P> Agency { get; }
        public ColliderBindings Bindings { get; }
        public ColliderHandle<P> Handle { get; private set; }
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        protected override bool OwnerValid => Agency.IsValid;
        private bool _connected;


        public ColliderComponent(ICollisionAgency<P> agency, ColliderBindings bindings)
            : base(Validate(agency, bindings), bindings.Release)
        {
            Agency = agency;
            Bindings = bindings;
            agency.Register(this);
        }

        private static Func<bool> Validate(ICollisionAgency<P> agency, ColliderBindings bindings)
        {
            SpatialValidation.Required(agency, nameof(agency));
            SpatialValidation.Required(bindings, nameof(bindings));
            if (!agency.IsValid) throw new ObjectDisposedException(nameof(agency));
            return bindings.IsValid;
        }

        public void Connect(ColliderHandle<P> handle)
        {
            ThrowIfInvalid();
            if (handle == null || !ReferenceEquals(handle.Component, this))
                throw new ArgumentException("The handle must refer to this component.", nameof(handle));
            if (_connected) throw new InvalidOperationException("The component already has a domain handle.");
            Handle = handle;
            _connected = true;
        }

        public virtual ColliderHandle<P> CreateHandle(CollisionSpace<P> space, object subject,
            ColliderCallbacks<P> callbacks, uint layers, uint masks) => new(space, this, subject, callbacks, layers,
                masks);

        protected override void OnDispose()
        {
            Agency.Unregister(this);
            var handle = Handle;
            Handle = null;
            handle?.Dispose();
        }
    }
}
