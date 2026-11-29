using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderComponent3D : IDisposable
    {
        ICollisionAgency3D Agency { get; }
        ColliderBindings3D Bindings { get; }
        ColliderHandle3D Handle { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
        event Action Disposed;
        void Connect(ColliderHandle3D handle);
        ColliderHandle3D CreateHandle(CollisionSpace3D space, object subject,
            ColliderCallbacks3D callbacks, uint layers, uint masks);
    }

    public class ColliderComponent3D : SpatialHandle, IColliderComponent3D
    {
        public ICollisionAgency3D Agency { get; }
        public ColliderBindings3D Bindings { get; }
        public ColliderHandle3D Handle { get; private set; }
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        protected override bool OwnerValid => Agency.IsValid;
        private bool _connected;


        public ColliderComponent3D(ICollisionAgency3D agency, ColliderBindings3D bindings)
            : base(Validate(agency, bindings), bindings.Release)
        {
            Agency = agency;
            Bindings = bindings;
            agency.Register(this);
        }

        private static Func<bool> Validate(ICollisionAgency3D agency, ColliderBindings3D bindings)
        {
            SpatialValidation.Required(agency, nameof(agency));
            SpatialValidation.Required(bindings, nameof(bindings));
            if (!agency.IsValid) throw new ObjectDisposedException(nameof(agency));
            return bindings.IsValid;
        }

        public void Connect(ColliderHandle3D handle)
        {
            ThrowIfInvalid();
            if (handle == null || !ReferenceEquals(handle.Component, this))
                throw new ArgumentException("The handle must refer to this component.", nameof(handle));
            if (_connected) throw new InvalidOperationException("The component already has a domain handle.");
            Handle = handle;
            _connected = true;
        }

        public virtual ColliderHandle3D CreateHandle(CollisionSpace3D space, object subject,
            ColliderCallbacks3D callbacks, uint layers, uint masks) => new(space, this, subject, callbacks, layers,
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
