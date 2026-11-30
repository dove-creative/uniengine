#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class CollisionSpace3DUnity : CollisionSpace3D
    {
        public new CollisionAgency3DUnity Agency => (CollisionAgency3DUnity)base.Agency;

        public CollisionSpace3DUnity() : this(new CollisionAgency3DUnity()) { }
        public CollisionSpace3DUnity(CollisionAgency3DUnity agency) : base(agency) { }

        public ColliderHandle<Vector3> CreateUnityCollider<T>(object subject, Transform3D? pose = null,
            ColliderCallbacks<Vector3> callbacks = null, uint layers = 1U,
                uint masks = uint.MaxValue) where T : U.Collider =>
            BindCollider(Agency.CreateUnityCollider<T>(ValidateSubject(subject, pose)), subject, callbacks, layers,
                masks);

        public ColliderHandle<Vector3> BindCollider(U.Collider source, object subject,
            SpatialOwnership ownership = SpatialOwnership.Owned,
            ColliderCallbacks<Vector3> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            UnitySpatialValidation.Required(subject, nameof(subject));
            return BindCollider(Agency.CreateColliderComponent(source, ownership), subject, callbacks, layers, masks);
        }
        private static Transform3D? ValidateSubject(object subject, Transform3D? pose)
        {
            UnitySpatialValidation.Required(subject, nameof(subject));
            return pose;
        }
    }
}
#endif
