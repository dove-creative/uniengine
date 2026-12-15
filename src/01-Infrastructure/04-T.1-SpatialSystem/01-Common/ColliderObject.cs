using System;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderObject<TPosition> : IDisposable
    {
        ICollisionAgency<TPosition> Agency { get; }
        ColliderBindings Bindings { get; }
        bool IsConnected { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;
        void Connect();
        void Disconnect();
    }

    public class ColliderObject<TPosition> : SpatialHandle, IColliderObject<TPosition>
    {
        // Front
        public ICollisionAgency<TPosition> Agency { get; }
        public ColliderBindings Bindings { get; }
        public bool IsConnected { get; private set; }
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

        public void Connect()
        {
            ThrowIfInvalid();
            if (_connectedOnce) throw new InvalidOperationException("A collider object can be connected only once.");
            _connectedOnce = true;
            IsConnected = true;
        }

        public void Disconnect() => IsConnected = false;

        protected override void OnDispose()
        {
            IsConnected = false;
            Agency.Unregister(this);
        }
    }
}
