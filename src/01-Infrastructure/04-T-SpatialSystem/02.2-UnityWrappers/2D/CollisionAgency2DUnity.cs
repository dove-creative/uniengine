#if UNITY_2022_3_OR_NEWER
using BlackThunder.UniEngine.Objects;
using UnityEngine.SceneManagement;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class CollisionAgency2DUnity : CollisionAgency2D
    {
        // Front
        public U.PhysicsScene2D Source { get { ThrowIfInvalid(); return _context.Scene; } }
        public SpatialOwnership Ownership => _context.Ownership;

        // Internal
        private readonly UnitySpaceContext2D _context;


        // Content
        public CollisionAgency2DUnity() : this(new UnitySpaceContext2D()) { }

        public CollisionAgency2DUnity(
            U.PhysicsScene2D source,
            SpatialOwnership? ownership = null,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.External)
            : this(new UnitySpaceContext2D(source, ownership, simulationMode)) { }

        public CollisionAgency2DUnity(
            Scene source,
            SpatialOwnership? ownership = null,
            SpatialSimulationMode simulationMode = SpatialSimulationMode.External)
            : this(U.PhysicsSceneExtensions2D.GetPhysicsScene2D(source), ownership, simulationMode) { }

        private CollisionAgency2DUnity(UnitySpaceContext2D context)
            : base(context.CreateBindings(), context.SimulationMode)
        {
            _context = context;
            context.Attach(this);
        }

        protected override void PrepareUpdate() { _context.Prune(); _context.ApplyDirtyFilters(); }

        public ColliderHandle2DUnity CreateColliderComponent(
            U.Collider2D source, SpatialOwnership ownership = SpatialOwnership.Owned)
        {
            ThrowIfInvalid();
            return _context.CreateHandle(source, ownership);
        }

        public ColliderHandle2DUnity CreateUnityCollider<T>(Transform2D? pose = null) where T : U.Collider2D
        {
            ThrowIfInvalid();
            var actualPose = pose ?? new Transform2D(System.Numerics.Vector2.Zero, 0f);
            UnitySpatialValidation.Pose(actualPose, nameof(pose));
            return _context.CreateUnityCollider<T>(actualPose);
        }
    }
}
#endif
