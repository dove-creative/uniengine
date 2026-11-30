#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal static class UnityColliderFactory3D
    {
        public static ColliderHandle3D Create(CollisionSpace<Vector3> space, ColliderHandle3DUnity handle,
            object subject,
            ColliderCallbacks<Vector3> callbacks, uint layers, uint masks) =>
            handle.Reference.Value switch
            {
                U.BoxCollider _ => new BoxCollider3DUnity(space, handle, subject, callbacks, layers, masks),
                U.SphereCollider _ => new SphereCollider3DUnity(space, handle, subject, callbacks, layers, masks),
                U.CapsuleCollider _ => new CapsuleCollider3DUnity(space, handle, subject, callbacks, layers, masks),
                U.MeshCollider _ => new MeshCollider3DUnity(space, handle, subject, callbacks, layers, masks),
                U.TerrainCollider _ => new TerrainCollider3DUnity(space, handle, subject, callbacks, layers, masks),
                _ => new Collider3DUnity(space, handle, subject, callbacks, layers, masks),
            };
    }
}
#endif
