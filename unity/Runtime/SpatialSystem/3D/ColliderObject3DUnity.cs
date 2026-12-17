using System;
using System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    [U.AddComponentMenu("")]
    public sealed class ColliderObject3DUnity : U.MonoBehaviour, IColliderObject3D
    {
        public U.Collider Source { get { RequireValid(); return (U.Collider)Reference.Value; } }
        public ICollisionAgency3D Agency { get; private set; }
        public ColliderBindings3D Bindings { get; private set; }
        public IColliderHandle<Vector3> Handle { get; private set; }
        ICollisionAgency<Vector3> IColliderObject<Vector3>.Agency => Agency;
        ColliderBindings IColliderObject<Vector3>.Bindings => Bindings;
        // Unity keeps one layer for each GameObject; null once the source is gone.
        public uint? Layers => Reference?.Value is U.Collider source && source
            ? UnityBindingUtility.Layers(source.gameObject) : (uint?)null;
        public bool IsValid => _lifetime != null && _lifetime.IsValid;
        public bool IsDisposed => _lifetime == null || _lifetime.IsDisposed;
        public event Action Disposed
        {
            add { RequireValid(); _lifetime.Disposed += value; }
            remove { if (_lifetime != null) _lifetime.Disposed -= value; }
        }
        internal UnityObjectReference Reference { get; private set; }
        private UnitySpaceContext3D _context;
        private UnityComponentLifetime _lifetime;
        private bool _connectedOnce;


        internal void Initialize(UnitySpaceContext3D context, UnityObjectReference reference)
        {
            _context = context;
            Reference = reference;
            Agency = context.Agency;
            Bindings = context.ColliderBindings(reference);
            _lifetime = new UnityComponentLifetime(() => Agency.IsValid && Bindings.IsValid(), () =>
            {
                Handle = null;
                Agency.Unregister(this);
                Bindings.Release?.Invoke();
            });
            Agency.Register(this);
        }

        public void Connect(IColliderHandle<Vector3> handle)
        {
            RequireValid();
            UnitySpatialValidation.Required(handle, nameof(handle));
            if (_connectedOnce) throw new InvalidOperationException("A collider object can be connected only once.");
            _connectedOnce = true;
            Handle = handle;
        }

        public void Disconnect()
        {
            if (Handle == null) return;
            Handle = null;
            if (!IsDisposed) _context.RestoreFilter(Reference);
        }

        private void RequireValid()
        {
            if (!IsValid) throw new ObjectDisposedException(nameof(ColliderObject3DUnity));
        }
        public void Dispose() => _lifetime?.Dispose();
        private void OnDestroy() => Dispose();
        private void OnTriggerEnter(U.Collider other) => Trigger(other, true);
        private void OnTriggerExit(U.Collider other) => Trigger(other, false);
        private void Trigger(U.Collider other, bool entering)
        {
            if (!IsDisposed && Reference.Value is U.Collider source && source)
                _context.Trigger(source, other, entering);
        }

    }
}
