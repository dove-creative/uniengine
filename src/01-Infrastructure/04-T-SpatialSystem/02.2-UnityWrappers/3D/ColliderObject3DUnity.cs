#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using System;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    [U.AddComponentMenu("")]
    public sealed class ColliderObject3DUnity : U.MonoBehaviour, IColliderObject3D
    {
        public U.Collider Source { get { RequireValid(); return (U.Collider)Reference.Value; } }
        public ICollisionAgency3D Agency { get; private set; }
        public ColliderBindings3D Bindings { get; private set; }
        public ColliderHandle<Vector3> Handle { get; private set; }
        ICollisionAgency<Vector3> IColliderObject<Vector3>.Agency => Agency;
        ColliderBindings IColliderObject<Vector3>.Bindings => Bindings;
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
        private bool _connected;


        internal void Initialize(UnitySpaceContext3D context, UnityObjectReference reference)
        {
            _context = context;
            Reference = reference;
            Agency = context.Agency;
            Bindings = context.ColliderBindings(reference);
            _lifetime = new UnityComponentLifetime(() => Agency.IsValid && Bindings.IsValid(), () =>
            {
                Agency.Unregister(this);
                var handle = Handle;
                Handle = null;
                handle?.Dispose();
                Bindings.Release?.Invoke();
            });
            Agency.Register(this);
        }

        public void Connect(ColliderHandle<Vector3> handle)
        {
            RequireValid();
            if (handle == null || !ReferenceEquals(handle.ColliderObject, this))
                throw new ArgumentException("The handle must refer to this collider object.", nameof(handle));
            if (_connected) throw new InvalidOperationException("The collider object is already connected.");
            Handle = handle;
            _connected = true;
            _context.MarkFilterDirty(Reference);
        }

        public ColliderHandle<Vector3> CreateHandle(CollisionSpace<Vector3> space, object subject,
            ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
        {
            RequireValid();
            return UnityColliderFactory3D.Create(space, this, subject, callbacks, layers, masks);
        }

        private void RequireValid()
        {
            if (!IsValid) throw new ObjectDisposedException(nameof(ColliderObject3DUnity));
        }
        public void Dispose() => _lifetime?.Dispose();
        private void OnDestroy() => Dispose();
        private void OnEnable() { if (_context != null && !IsDisposed) _context.MarkFilterDirty(Reference); }
        private void OnDisable() { if (_context != null && !IsDisposed) _context.MarkFilterDirty(Reference); }
        private void OnTriggerEnter(U.Collider other) => Trigger(other, true);
        private void OnTriggerExit(U.Collider other) => Trigger(other, false);
        private void Trigger(U.Collider other, bool entering)
        {
            if (!IsDisposed && Reference.Value is U.Collider source && source)
                _context.Trigger(source, other, entering);
        }

    }
}
#endif
