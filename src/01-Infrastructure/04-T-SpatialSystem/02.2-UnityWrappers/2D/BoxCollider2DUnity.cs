#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class BoxCollider2DUnity : BoxCollider2D
    {
        public U.BoxCollider2D Source { get { ThrowIfInvalid(); return (U.BoxCollider2D)_reference.Value; } }
        private readonly UnityObjectReference _reference;

        private static U.BoxCollider2D Native(UnityObjectReference reference) => (U.BoxCollider2D)reference.Value;


        internal BoxCollider2DUnity(CollisionSpace<Vector2> space, ColliderObject2DUnity colliderObject,
            object subject, ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
            : base(space, colliderObject,
                UnityBindingUtility.Property<N.Vector2>(
                    () => UnityBindingUtility.Common(Native(colliderObject.Reference).size),
                    value => Native(colliderObject.Reference).size = UnityBindingUtility.Native(value)),
                UnityBindingUtility.Property<N.Vector2>(
                    () => UnityBindingUtility.Common(Native(colliderObject.Reference).offset),
                    value => Native(colliderObject.Reference).offset = UnityBindingUtility.Native(value)), subject,
                        callbacks, layers, masks) =>
                    _reference = colliderObject.Reference;
    }
}
#endif
