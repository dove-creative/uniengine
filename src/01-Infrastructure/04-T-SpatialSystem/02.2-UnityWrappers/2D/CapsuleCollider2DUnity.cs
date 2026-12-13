#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class CapsuleCollider2DUnity : CapsuleCollider2D
    {
        public U.CapsuleCollider2D Source { get { ThrowIfInvalid(); return (U.CapsuleCollider2D)_reference.Value; } }
        private readonly UnityObjectReference _reference;

        private static U.CapsuleCollider2D Native(UnityObjectReference reference) =>
            (U.CapsuleCollider2D)reference.Value;


        internal CapsuleCollider2DUnity(CollisionSpace<Vector2> space, ColliderObject2DUnity colliderObject,
            object subject, ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
            : base(space, colliderObject,
                UnityBindingUtility.Property<N.Vector2>(
                    () => UnityBindingUtility.Common(Native(colliderObject.Reference).size),
                    value => Native(colliderObject.Reference).size = UnityBindingUtility.Native(value)),
                UnityBindingUtility.Property<N.Vector2>(
                    () => UnityBindingUtility.Common(Native(colliderObject.Reference).offset),
                    value => Native(colliderObject.Reference).offset = UnityBindingUtility.Native(value)),
                UnityBindingUtility.Property<CapsuleDirection2D>(
                    () => UnityBindingUtility.Common(Native(colliderObject.Reference).direction),
                    value => Native(colliderObject.Reference).direction = UnityBindingUtility.Native(value)), subject,
                        callbacks, layers, masks) =>
                    _reference = colliderObject.Reference;
    }
}
#endif
