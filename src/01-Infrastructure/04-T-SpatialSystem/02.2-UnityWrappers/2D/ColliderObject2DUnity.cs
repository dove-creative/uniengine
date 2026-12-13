#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using System;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    [U.AddComponentMenu("")]
    public sealed class ColliderObject2DUnity : U.MonoBehaviour, IColliderObject2D
    {
        public U.Collider2D Source { get { RequireValid(); return (U.Collider2D)Reference.Value; } }
        public ICollisionAgency2D Agency { get; private set; }
        public ColliderBindings2D Bindings { get; private set; }
        public ColliderHandle<Vector2> Handle { get; private set; }
        ICollisionAgency<Vector2> IColliderObject<Vector2>.Agency => Agency;
        ColliderBindings IColliderObject<Vector2>.Bindings => Bindings;
        public bool IsValid => _lifetime != null && _lifetime.IsValid;
        public bool IsDisposed => _lifetime == null || _lifetime.IsDisposed;
        public event Action Disposed
        {
            add { RequireValid(); _lifetime.Disposed += value; }
            remove { if (_lifetime != null) _lifetime.Disposed -= value; }
        }
        internal UnityObjectReference Reference { get; private set; }
        private UnitySpaceContext2D _context;
        private UnityComponentLifetime _lifetime;
        private bool _connected;


        internal void Initialize(UnitySpaceContext2D context, UnityObjectReference reference)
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

        public void Connect(ColliderHandle<Vector2> handle)
        {
            RequireValid();
            if (handle == null || !ReferenceEquals(handle.ColliderObject, this))
                throw new ArgumentException("The handle must refer to this collider object.", nameof(handle));
            if (_connected) throw new InvalidOperationException("The collider object is already connected.");
            Handle = handle;
            _connected = true;
            _context.MarkFilterDirty(Reference);
        }

        public ColliderHandle<Vector2> CreateHandle(CollisionSpace<Vector2> space, object subject,
            ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
        {
            RequireValid();
            return UnityColliderFactory2D.Create(space, this, subject, callbacks, layers, masks);
        }

        private void RequireValid()
        {
            if (!IsValid) throw new ObjectDisposedException(nameof(ColliderObject2DUnity));
        }
        public void Dispose() => _lifetime?.Dispose();
        private void OnDestroy() => Dispose();
        private void OnEnable() { if (_context != null && !IsDisposed) _context.MarkFilterDirty(Reference); }
        private void OnDisable() { if (_context != null && !IsDisposed) _context.MarkFilterDirty(Reference); }
        private void OnTriggerEnter2D(U.Collider2D other) => Trigger(other, true);
        private void OnTriggerExit2D(U.Collider2D other) => Trigger(other, false);
        private void Trigger(U.Collider2D other, bool entering)
        {
            if (!IsDisposed && Reference.Value is U.Collider2D source && source)
                _context.Trigger(source, other, entering);
        }
        private void OnCollisionEnter2D(U.Collision2D collision) => Contact(collision, CollisionPhase.Enter);
        private void OnCollisionStay2D(U.Collision2D collision) => Contact(collision, CollisionPhase.Stay);
        private void OnCollisionExit2D(U.Collision2D collision) => Contact(collision, CollisionPhase.Exit);
        private void Contact(U.Collision2D collision, CollisionPhase phase)
        {
            if (!IsDisposed && Reference.Value is U.Collider2D source && source)
                _context.Contact(source, collision, phase);
        }
    }
}
#endif
