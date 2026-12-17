using System;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderObject<TPosition> : IDisposable
    {
        ICollisionAgency<TPosition> Agency { get; }
        ColliderBindings Bindings { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;

        // The layer the engine keeps on its own object; null when only the handle keeps one.
        uint? Layers => null;

        // The connected handle; null before the connection and after it ended.
        IColliderHandle<TPosition> Handle { get; }
        void Connect(IColliderHandle<TPosition> handle);
        void Disconnect();
    }

    public class ColliderObject<TPosition> : SpatialHandle, IColliderObject<TPosition>
    {
        // Front
        public ICollisionAgency<TPosition> Agency { get; }
        public ColliderBindings Bindings { get; }
        public IColliderHandle<TPosition> Handle { get; private set; }
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }

        // Internal
        protected override bool OwnerValid => Agency.IsValid;
        private bool _connectedOnce;


        // Content
        public ColliderObject(ICollisionAgency<TPosition> agency, ColliderBindings bindings)
            : base(Validate(agency, bindings), bindings.Release)
        {
            Agency = agency;
            Bindings = bindings;
            agency.Register(this);
        }

        private static Func<bool> Validate(ICollisionAgency<TPosition> agency, ColliderBindings bindings)
        {
            SpatialValidation.Required(agency, nameof(agency));
            SpatialValidation.Required(bindings, nameof(bindings));
            if (!agency.IsValid) throw new ObjectDisposedException(nameof(agency));
            return bindings.IsValid;
        }

        public void Connect(IColliderHandle<TPosition> handle)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(handle, nameof(handle));
            if (_connectedOnce) throw new InvalidOperationException("A collider object can be connected only once.");
            _connectedOnce = true;
            Handle = handle;
        }

        public void Disconnect() => Handle = null;

        protected override void OnDispose()
        {
            Handle = null;
            Agency.Unregister(this);
        }
    }
}
