#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class MeshCollider3DUnity : ColliderHandle3D
    {
        public U.MeshCollider Source { get { ThrowIfInvalid(); return (U.MeshCollider)_reference.Value; } }
        private readonly UnityObjectReference _reference;


        internal MeshCollider3DUnity(CollisionSpace<Vector3> space, ColliderHandle3DUnity handle, object subject,
            ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
            : base(space, handle, subject, callbacks, layers, masks) => _reference = handle.Reference;
    }
}
#endif
