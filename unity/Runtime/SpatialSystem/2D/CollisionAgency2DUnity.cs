using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using UnityEngine.SceneManagement;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    [U.AddComponentMenu("UniEngine/Collision Agency 2D Unity")]
    public sealed class CollisionAgency2DUnity : U.MonoBehaviour, ICollisionAgency2D,
        IScreenRayAgency<Vector2>, IUnityAgencySettings
    {
        public U.PhysicsScene2D Source { get { RequireValid(); return _context.Scene; } }
        public SpatialOwnership Ownership { get { RequireValid(); return _context.Ownership; } }
        public SpatialSimulationMode SimulationMode => _runtime?.SimulationMode ?? _simulationMode;
        public CollisionAgencyBindings2D Bindings => (CollisionAgencyBindings2D)Runtime.Bindings;
        CollisionAgencyBindings<Vector2> ICollisionAgency<Vector2>.Bindings => Bindings;
        public IReadOnlyCollection<IColliderObject<Vector2>> ColliderObjects =>
            _runtime?.ColliderObjects ?? Array.Empty<IColliderObject<Vector2>>();
        public bool IsDisposed => _disposed || (_runtime?.IsDisposed ?? false);
        public bool IsValid
        {
            get
            {
                if (!this) Dispose();
                if (IsDisposed || !U.Application.isPlaying) return false;
                EnsureInitialized();
                return _runtime.IsValid;
            }
        }
        public SpatialBoundsRequest<Vector2>? RequestedBounds => Runtime.RequestedBounds;
        public event Action Disposed
        {
            add => Runtime.Disposed += value;
            remove { if (_runtime != null) _runtime.Disposed -= value; }
        }
        public event Action RequestedBoundsChanged
        {
            add => Runtime.RequestedBoundsChanged += value;
            remove { if (_runtime != null) _runtime.RequestedBoundsChanged -= value; }
        }

        bool IUnityAgencySettings.IsInitialized => _runtime != null;
        bool IUnityAgencySettings.CanApplyBounds => !IsDisposed && _runtime != null;

        [U.SerializeField] private SpatialSimulationMode _simulationMode = SpatialSimulationMode.External;
        [U.SerializeField] private SpatialBoundsMode _boundsMode = SpatialBoundsMode.None;
        [U.SerializeField] private U.Vector2 _min = -U.Vector2.one;
        [U.SerializeField] private U.Vector2 _max = U.Vector2.one;

        private UnitySpaceContext2D _context;
        private UnityAgencyRuntime<Vector2> _runtime;
        private bool _disposed;
        private UnityAgencyRuntime<Vector2> Runtime { get { RequireValid(); return _runtime; } }


        IReadOnlyList<AgencyRaycastHit<Vector2>> IScreenRayAgency<Vector2>.RaycastScreen(
            ScreenRayProjection projection, SpatialQueryFilter filter)
        {
            RequireValid();
            return _context.RaycastScreen(projection);
        }


        public static CollisionAgency2DUnity Create() => Create(new UnitySpaceContext2D());

        public static CollisionAgency2DUnity Create(U.PhysicsScene2D source,
            SpatialOwnership? ownership = null,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.External) =>
            Create(new UnitySpaceContext2D(source, ownership, simulationMode));

        public static CollisionAgency2DUnity Create(Scene source,
            SpatialOwnership? ownership = null,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.External) =>
            Create(U.PhysicsSceneExtensions2D.GetPhysicsScene2D(source), ownership, simulationMode);

        private static CollisionAgency2DUnity Create(UnitySpaceContext2D context) =>
            UnityBindingUtility.CreateAgency<CollisionAgency2DUnity>(context.OwnerScene,
                agency => agency.Initialize(context, agency.gameObject));

        private void Awake()
        {
            if (!IsDisposed) EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (_runtime != null) return;
            var owner = gameObject.scene;
            var scene = U.PhysicsSceneExtensions2D.GetPhysicsScene2D(owner);
            Initialize(new UnitySpaceContext2D(scene, SpatialOwnership.Borrowed, _simulationMode, owner), null);
        }

        private void Initialize(UnitySpaceContext2D context, U.GameObject ownedHost)
        {
            var runtime = new UnityAgencyRuntime<Vector2>(this, context.CreateBindings(), context.SimulationMode,
                () => { context.Prune(); context.ApplyDirtyFilters(); }, ownedHost,
                () => UnityAgencyRuntime<Vector2>.InitialRequest(_boundsMode, UnityBindingUtility.Common(_min),
                    UnityBindingUtility.Common(_max)));
            context.Attach(this);
            _simulationMode = context.SimulationMode;
            _context = context;
            _runtime = runtime;
        }

        private void RequireValid()
        {
            if (!IsValid) throw new ObjectDisposedException(nameof(CollisionAgency2DUnity));
        }

        private void OnDestroy() => Dispose();

        public void Dispose()
        {
            if (IsDisposed) return;
            _disposed = true;
            _runtime?.Dispose();
        }

        public void Connect() => Runtime.ConnectSpace();
        public void CancelConnection() => _runtime?.CancelConnection();
        public void Register(IColliderObject<Vector2> colliderObject) => Runtime.Register(colliderObject);
        public void Unregister(IColliderObject<Vector2> colliderObject) => _runtime?.Unregister(colliderObject);
        public void Advance(float deltaTime) => Runtime.Advance(deltaTime);

        // Requests the inspector bounds; the connected space applies them at once.
        public void ApplyBounds() =>
            Runtime.RequestBounds(UnityAgencyRuntime<Vector2>.Request(_boundsMode, UnityBindingUtility.Common(_min),
                UnityBindingUtility.Common(_max)));

        public ColliderObject2DUnity CreateColliderObject(
            U.Collider2D source, SpatialOwnership ownership = SpatialOwnership.Owned)
        {
            RequireValid();
            return _context.CreateColliderObject(source, ownership);
        }

        public ColliderObject2DUnity CreateUnityCollider<T>(Transform2D? pose = null) where T : U.Collider2D
        {
            RequireValid();
            var actualPose = pose ?? new Transform2D(Vector2.Zero, 0f);
            UnitySpatialValidation.Pose(actualPose, nameof(pose));
            return _context.CreateUnityCollider<T>(actualPose);
        }
    }
}
