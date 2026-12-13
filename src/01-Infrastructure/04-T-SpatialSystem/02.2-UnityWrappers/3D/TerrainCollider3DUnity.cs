#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class TerrainCollider3DUnity : ColliderHandle3D
    {
        public U.TerrainCollider Source { get { ThrowIfInvalid(); return (U.TerrainCollider)_reference.Value; } }
        private readonly UnityObjectReference _reference;


        internal TerrainCollider3DUnity(CollisionSpace<Vector3> space, ColliderObject3DUnity colliderObject,
            object subject, ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
            : base(space, colliderObject, subject, callbacks, layers, masks) => _reference = colliderObject.Reference;
    }
}
#endif
