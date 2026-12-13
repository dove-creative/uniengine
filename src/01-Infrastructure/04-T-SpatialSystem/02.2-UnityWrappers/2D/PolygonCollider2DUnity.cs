#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class PolygonCollider2DUnity : ColliderHandle2D
    {
        public U.PolygonCollider2D Source { get { ThrowIfInvalid(); return (U.PolygonCollider2D)_reference.Value; } }
        private readonly UnityObjectReference _reference;


        internal PolygonCollider2DUnity(CollisionSpace<Vector2> space, ColliderObject2DUnity colliderObject,
            object subject, ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
            : base(space, colliderObject, subject, callbacks, layers, masks) => _reference = colliderObject.Reference;
    }
}
#endif
