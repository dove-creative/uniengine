#if UNITY_2022_3_OR_NEWER
using System;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal interface IUnityAgencySettings
    {
        bool IsInitialized { get; }
        bool IsDisposed { get; }
        bool CanApplyBounds { get; }
        void ApplyBounds();
    }

    internal sealed class UnityAgencyRuntime<P> : CollisionAgency<P>
    {
        public bool IsConnected => _space != null && !_space.IsDisposed;
        protected override ICollisionAgency<P> ColliderObjectOwner { get; }

        private readonly Action _prepareUpdate;
        private readonly U.GameObject _ownedHost;
        private CollisionSpace<P> _space;


        public UnityAgencyRuntime(ICollisionAgency<P> owner, CollisionAgencyBindings<P> bindings,
            SpatialSimulationMode mode, Action prepareUpdate, U.GameObject ownedHost) : base(bindings, mode)
        {
            ColliderObjectOwner = owner;
            _prepareUpdate = prepareUpdate;
            _ownedHost = ownedHost;
        }

        public void InitializeSpace(CollisionSpace<P> space, SpatialBoundsMode mode, P min, P max)
        {
            ThrowIfInvalid();
            if (space == null || !ReferenceEquals(space.Agency, ColliderObjectOwner) || _space != null)
                throw new InvalidOperationException("The space must be connecting to this agency.");
            ApplyBounds(space, mode, min, max);
            _space = space;
        }

        public void ApplyBounds(SpatialBoundsMode mode, P min, P max)
        {
            ThrowIfInvalid();
            if (!IsConnected) throw new InvalidOperationException("Connect a space before applying bounds.");
            ApplyBounds(_space, mode, min, max);
        }

        private static void ApplyBounds(CollisionSpace<P> space, SpatialBoundsMode mode, P min, P max)
        {
            if (mode == SpatialBoundsMode.None) space.ClearBounds();
            else space.SetBounds(new SpatialBounds<P>(min, max), mode);
        }

        protected override void PrepareUpdate() => _prepareUpdate();

        protected override void OnDispose()
        {
            var space = _space;
            _space = null;
            try { space?.Dispose(); }
            finally { UnityBindingUtility.DestroyOwned(_ownedHost); }
        }
    }
}
#endif
