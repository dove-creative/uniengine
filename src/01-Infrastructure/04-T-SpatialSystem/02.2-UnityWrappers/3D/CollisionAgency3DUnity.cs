#if UNITY_2022_3_OR_NEWER
using BlackThunder.UniEngine.Objects;
using UnityEngine.SceneManagement;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class CollisionAgency3DUnity : CollisionAgency3D
    {
        // Front
        public U.PhysicsScene Source { get { ThrowIfInvalid(); return _context.Scene; } }
        public SpatialOwnership Ownership => _context.Ownership;

        // Internal
        private readonly UnitySpaceContext3D _context;


        // Content
        public CollisionAgency3DUnity() : this(new UnitySpaceContext3D()) { }

        public CollisionAgency3DUnity(
            U.PhysicsScene source,
            SpatialOwnership? ownership = null,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.External)
            : this(new UnitySpaceContext3D(source, ownership, simulationMode)) { }

        public CollisionAgency3DUnity(
            Scene source,
            SpatialOwnership? ownership = null,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.External)
            : this(U.PhysicsSceneExtensions.GetPhysicsScene(source), ownership, simulationMode) { }

        private CollisionAgency3DUnity(UnitySpaceContext3D context)
            : base(context.CreateBindings(), context.SimulationMode)
        {
            _context = context;
            context.Attach(this);
        }

        protected override void PrepareUpdate() { _context.Prune(); _context.ApplyDirtyFilters(); }

        public ColliderHandle3DUnity CreateColliderComponent(
            U.Collider source, SpatialOwnership ownership = SpatialOwnership.Owned)
        {
            ThrowIfInvalid();
            return _context.CreateHandle(source, ownership);
        }

        public ColliderHandle3DUnity CreateUnityCollider<T>(Transform3D? pose = null) where T : U.Collider
        {
            ThrowIfInvalid();
            var actualPose = pose ?? new Transform3D(System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity);
            UnitySpatialValidation.Pose(actualPose, nameof(pose));
            return _context.CreateUnityCollider<T>(actualPose);
        }
    }
}
#endif
