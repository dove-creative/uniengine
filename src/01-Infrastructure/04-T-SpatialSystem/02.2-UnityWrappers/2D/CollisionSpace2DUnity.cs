#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class CollisionSpace2DUnity : CollisionSpace2D
    {
        public new CollisionAgency2DUnity Agency => (CollisionAgency2DUnity)base.Agency;

        public CollisionSpace2DUnity() : this(new CollisionAgency2DUnity()) { }
        public CollisionSpace2DUnity(CollisionAgency2DUnity agency) : base(agency) { }

        public ColliderHandle<Vector2> CreateUnityCollider<T>(object subject, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U,
                uint masks = uint.MaxValue) where T : U.Collider2D =>
            BindCollider(Agency.CreateUnityCollider<T>(ValidateSubject(subject, pose)), subject, callbacks, layers,
                masks);

        public ColliderHandle<Vector2> BindCollider(U.Collider2D source, object subject,
            SpatialOwnership ownership = SpatialOwnership.Owned,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            UnitySpatialValidation.Required(subject, nameof(subject));
            return BindCollider(Agency.CreateColliderComponent(source, ownership), subject, callbacks, layers, masks);
        }
        private static Transform2D? ValidateSubject(object subject, Transform2D? pose)
        {
            UnitySpatialValidation.Required(subject, nameof(subject));
            return pose;
        }
    }
}
#endif
