#if UNITY_2022_3_OR_NEWER
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class Collider2DUnity : ColliderHandle2D
    {
        public U.Collider2D Source { get { ThrowIfInvalid(); return (U.Collider2D)_reference.Value; } }
        private readonly UnityObjectReference _reference;


        internal Collider2DUnity(CollisionSpace2D space, ColliderHandle2DUnity handle, object subject,
            ColliderCallbacks2D callbacks, uint layers, uint masks)
            : base(space, handle, subject, callbacks, layers, masks) => _reference = handle.Reference;
    }
}
#endif
