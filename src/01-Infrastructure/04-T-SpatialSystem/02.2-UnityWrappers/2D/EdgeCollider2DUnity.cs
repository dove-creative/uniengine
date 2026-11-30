#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class EdgeCollider2DUnity : ColliderHandle2D
    {
        public U.EdgeCollider2D Source { get { ThrowIfInvalid(); return (U.EdgeCollider2D)_reference.Value; } }
        private readonly UnityObjectReference _reference;


        internal EdgeCollider2DUnity(CollisionSpace<Vector2> space, ColliderHandle2DUnity handle, object subject,
            ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
            : base(space, handle, subject, callbacks, layers, masks) => _reference = handle.Reference;
    }
}
#endif
