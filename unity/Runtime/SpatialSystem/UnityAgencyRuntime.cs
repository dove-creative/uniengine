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

    internal sealed class UnityAgencyRuntime<TPosition> : CollisionAgency<TPosition>
    {
        public override SpatialBoundsRequest<TPosition>? RequestedBounds =>
            _requestFixed ? _requestedBounds : _inspectorRequest();
        protected override ICollisionAgency<TPosition> ColliderObjectOwner { get; }

        private readonly Action _prepareUpdate;
        private readonly U.GameObject _ownedHost;
        private readonly Func<SpatialBoundsRequest<TPosition>?> _inspectorRequest;
        private SpatialBoundsRequest<TPosition>? _requestedBounds;
        private bool _requestFixed;


        public UnityAgencyRuntime(ICollisionAgency<TPosition> owner, CollisionAgencyBindings<TPosition> bindings,
            SpatialSimulationMode mode, Action prepareUpdate, U.GameObject ownedHost,
            Func<SpatialBoundsRequest<TPosition>?> inspectorRequest) : base(bindings, mode)
        {
            ColliderObjectOwner = owner;
            _prepareUpdate = prepareUpdate;
            _ownedHost = ownedHost;
            _inspectorRequest = inspectorRequest;
        }

        // The inspector fields stay the request until a space connects or bounds are applied.
        public void ConnectSpace(ICollisionSpace<TPosition> space)
        {
            Connect(space);
            if (_requestFixed) return;
            _requestedBounds = _inspectorRequest();
            _requestFixed = true;
        }

        public void RequestBounds(SpatialBoundsRequest<TPosition> request)
        {
            ThrowIfInvalid();
            _requestedBounds = request;
            _requestFixed = true;
            NotifyRequestedBoundsChanged();
        }

        // Inspector bounds request nothing until a mode other than None is chosen.
        public static SpatialBoundsRequest<TPosition>? InitialRequest(SpatialBoundsMode mode, TPosition min,
            TPosition max) =>
            mode == SpatialBoundsMode.None ? (SpatialBoundsRequest<TPosition>?)null : Request(mode, min, max);

        public static SpatialBoundsRequest<TPosition> Request(SpatialBoundsMode mode, TPosition min, TPosition max) =>
            mode == SpatialBoundsMode.None
                ? new SpatialBoundsRequest<TPosition>(mode)
                : new SpatialBoundsRequest<TPosition>(mode, new SpatialBounds<TPosition>(min, max));

        protected override void PrepareUpdate() => _prepareUpdate();

        protected override void OnDispose()
        {
            try { base.OnDispose(); }
            finally { UnityBindingUtility.DestroyOwned(_ownedHost); }
        }
    }
}
