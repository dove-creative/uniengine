using System;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IRigidbodyObject2D : IDisposable
    {
        IPhysicalAgency2D Agency { get; }
        RigidbodyBindings2D Bindings { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;

        // The connected handle; null before the connection and after it ended.
        IRigidbodyHandle2D Handle { get; }
        void Connect(IRigidbodyHandle2D handle);
        void Disconnect();
    }

    public class RigidbodyObject2D : SpatialHandle, IRigidbodyObject2D
    {
        // Front
        public IPhysicalAgency2D Agency { get; }
        public RigidbodyBindings2D Bindings { get; }
        public IRigidbodyHandle2D Handle { get; private set; }
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }

        // Internal
        protected override bool OwnerValid => Agency.IsValid;
        private bool _connectedOnce;


        // Content
        public RigidbodyObject2D(IPhysicalAgency2D agency, RigidbodyBindings2D bindings)
            : base(Validate(agency, bindings), bindings.Release)
        {
            Agency = agency;
            Bindings = bindings;
            agency.Register(this);
        }

        private static Func<bool> Validate(IPhysicalAgency2D agency, RigidbodyBindings2D bindings)
        {
            SpatialValidation.Required(agency, nameof(agency));
            SpatialValidation.Required(bindings, nameof(bindings));
            if (!agency.IsValid) throw new ObjectDisposedException(nameof(agency));
            return bindings.IsValid;
        }

        public void Connect(IRigidbodyHandle2D handle)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(handle, nameof(handle));
            if (_connectedOnce) throw new InvalidOperationException("A rigidbody object can be connected only once.");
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
