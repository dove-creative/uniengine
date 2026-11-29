using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderComponent2D : IDisposable
    {
        ICollisionAgency2D Agency { get; }
        ColliderBindings2D Bindings { get; }
        ColliderHandle2D Handle { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;
        void Connect(ColliderHandle2D handle);
        ColliderHandle2D CreateHandle(CollisionSpace2D space, object subject,
            ColliderCallbacks2D callbacks, uint layers, uint masks);
    }

    public class ColliderComponent2D : SpatialHandle, IColliderComponent2D
    {
        public ICollisionAgency2D Agency { get; }
        public ColliderBindings2D Bindings { get; }
        public ColliderHandle2D Handle { get; private set; }
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        protected override bool OwnerValid => Agency.IsValid;
        private bool _connected;


        public ColliderComponent2D(ICollisionAgency2D agency, ColliderBindings2D bindings)
            : base(Validate(agency, bindings), bindings.Release)
        {
            Agency = agency;
            Bindings = bindings;
            agency.Register(this);
        }

        private static Func<bool> Validate(ICollisionAgency2D agency, ColliderBindings2D bindings)
        {
            SpatialValidation.Required(agency, nameof(agency));
            SpatialValidation.Required(bindings, nameof(bindings));
            if (!agency.IsValid) throw new ObjectDisposedException(nameof(agency));
            return bindings.IsValid;
        }

        public void Connect(ColliderHandle2D handle)
        {
            ThrowIfInvalid();
            if (handle == null || !ReferenceEquals(handle.Component, this))
                throw new ArgumentException("The handle must refer to this component.", nameof(handle));
            if (_connected) throw new InvalidOperationException("The component already has a domain handle.");
            Handle = handle;
            _connected = true;
        }

        public virtual ColliderHandle2D CreateHandle(CollisionSpace2D space, object subject,
            ColliderCallbacks2D callbacks, uint layers, uint masks) => new(space, this, subject, callbacks, layers,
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
