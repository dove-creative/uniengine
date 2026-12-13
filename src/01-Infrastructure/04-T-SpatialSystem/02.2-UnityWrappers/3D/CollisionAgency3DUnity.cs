#if UNITY_2022_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using UnityEngine.SceneManagement;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    [U.AddComponentMenu("UniEngine/Collision Agency 3D Unity")]
    public sealed class CollisionAgency3DUnity : U.MonoBehaviour, ICollisionAgency3D,
        ICollisionSpaceInitializer<Vector3>, IUnityAgencySettings
    {
        public U.PhysicsScene Source { get { RequireValid(); return _context.Scene; } }
        public SpatialOwnership Ownership { get { RequireValid(); return _context.Ownership; } }
        public SpatialSimulationMode SimulationMode => _runtime?.SimulationMode ?? _simulationMode;
        public CollisionAgencyBindings3D Bindings => (CollisionAgencyBindings3D)Runtime.Bindings;
        CollisionAgencyBindings<Vector3> ICollisionAgency<Vector3>.Bindings => Bindings;
        public IReadOnlyCollection<IColliderObject<Vector3>> ColliderObjects =>
            _runtime?.ColliderObjects ?? Array.Empty<IColliderObject<Vector3>>();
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
        public event Action Disposed
        {
            add => Runtime.Disposed += value;
            remove { if (_runtime != null) _runtime.Disposed -= value; }
        }

        bool IUnityAgencySettings.IsInitialized => _runtime != null;
        bool IUnityAgencySettings.CanApplyBounds => !IsDisposed && _runtime?.IsConnected == true;

        [U.SerializeField] private SpatialSimulationMode _simulationMode = SpatialSimulationMode.External;
        [U.SerializeField] private SpatialBoundsMode _boundsMode = SpatialBoundsMode.None;
        [U.SerializeField] private U.Vector3 _min = -U.Vector3.one;
        [U.SerializeField] private U.Vector3 _max = U.Vector3.one;

        private UnitySpaceContext3D _context;
        private UnityAgencyRuntime<Vector3> _runtime;
        private bool _disposed;
        private UnityAgencyRuntime<Vector3> Runtime { get { RequireValid(); return _runtime; } }


        public static CollisionAgency3DUnity Create() => Create(new UnitySpaceContext3D());

        public static CollisionAgency3DUnity Create(U.PhysicsScene source,
            SpatialOwnership? ownership = null,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.External) =>
            Create(new UnitySpaceContext3D(source, ownership, simulationMode));

        public static CollisionAgency3DUnity Create(Scene source,
            SpatialOwnership? ownership = null,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.External) =>
            Create(U.PhysicsSceneExtensions.GetPhysicsScene(source), ownership, simulationMode);

        private static CollisionAgency3DUnity Create(UnitySpaceContext3D context) =>
            UnityBindingUtility.CreateAgency<CollisionAgency3DUnity>(context.OwnerScene,
                agency => agency.Initialize(context, agency.gameObject));

        private void Awake()
        {
            if (!IsDisposed) EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (_runtime != null) return;
            var owner = gameObject.scene;
            var scene = U.PhysicsSceneExtensions.GetPhysicsScene(owner);
            Initialize(new UnitySpaceContext3D(scene, SpatialOwnership.Borrowed, _simulationMode, owner), null);
        }

        private void Initialize(UnitySpaceContext3D context, U.GameObject ownedHost)
        {
            var runtime = new UnityAgencyRuntime<Vector3>(this, context.CreateBindings(), context.SimulationMode,
                () => { context.Prune(); context.ApplyDirtyFilters(); }, ownedHost);
            context.Attach(this);
            _simulationMode = context.SimulationMode;
            _context = context;
            _runtime = runtime;
        }

        private void RequireValid()
        {
            if (!IsValid) throw new ObjectDisposedException(nameof(CollisionAgency3DUnity));
        }

        private void OnDestroy() => Dispose();

        public void Dispose()
        {
            if (IsDisposed) return;
            _disposed = true;
            _runtime?.Dispose();
        }

        public void Connect() => Runtime.Connect();
        public void CancelConnection() => _runtime?.CancelConnection();
        public void Register(IColliderObject<Vector3> colliderObject) => Runtime.Register(colliderObject);
        public void Unregister(IColliderObject<Vector3> colliderObject) => _runtime?.Unregister(colliderObject);
        public void Advance(float deltaTime) => Runtime.Advance(deltaTime);

        void ICollisionSpaceInitializer<Vector3>.InitializeSpace(CollisionSpace<Vector3> space) =>
            Runtime.InitializeSpace(space, _boundsMode,
                UnityBindingUtility.Common(_min), UnityBindingUtility.Common(_max));

        public void ApplyBounds() =>
            Runtime.ApplyBounds(_boundsMode, UnityBindingUtility.Common(_min), UnityBindingUtility.Common(_max));

        public ColliderObject3DUnity CreateColliderObject(
            U.Collider source, SpatialOwnership ownership = SpatialOwnership.Owned)
        {
            RequireValid();
            return _context.CreateColliderObject(source, ownership);
        }

        public ColliderObject3DUnity CreateUnityCollider<T>(Transform3D? pose = null) where T : U.Collider
        {
            RequireValid();
            var actualPose = pose ?? new Transform3D(Vector3.Zero, System.Numerics.Quaternion.Identity);
            UnitySpatialValidation.Pose(actualPose, nameof(pose));
            return _context.CreateUnityCollider<T>(actualPose);
        }
    }
}
#endif
