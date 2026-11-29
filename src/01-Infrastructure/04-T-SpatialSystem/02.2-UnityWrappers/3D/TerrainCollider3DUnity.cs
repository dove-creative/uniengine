#if UNITY_2022_3_OR_NEWER
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class TerrainCollider3DUnity : ColliderHandle3D
    {
        public U.TerrainCollider Source { get { ThrowIfInvalid(); return (U.TerrainCollider)_reference.Value; } }
        private readonly UnityObjectReference _reference;


        internal TerrainCollider3DUnity(CollisionSpace3D space, ColliderHandle3DUnity handle, object subject,
            ColliderCallbacks3D callbacks, uint layers, uint masks)
            : base(space, handle, subject, callbacks, layers, masks) => _reference = handle.Reference;
    }
}
#endif
