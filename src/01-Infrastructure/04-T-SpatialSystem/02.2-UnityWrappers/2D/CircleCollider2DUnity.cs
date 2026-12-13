#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class CircleCollider2DUnity : CircleCollider2D
    {
        public U.CircleCollider2D Source { get { ThrowIfInvalid(); return (U.CircleCollider2D)_reference.Value; } }
        private readonly UnityObjectReference _reference;

        private static U.CircleCollider2D Native(UnityObjectReference reference) => (U.CircleCollider2D)reference.Value;


        internal CircleCollider2DUnity(CollisionSpace<Vector2> space, ColliderObject2DUnity colliderObject,
            object subject, ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
            : base(space, colliderObject,
                UnityBindingUtility.Property<float>(
                    () => Native(colliderObject.Reference).radius,
                    value => Native(colliderObject.Reference).radius = value),
                UnityBindingUtility.Property<N.Vector2>(
                    () => UnityBindingUtility.Common(Native(colliderObject.Reference).offset),
                    value => Native(colliderObject.Reference).offset = UnityBindingUtility.Native(value)), subject,
                        callbacks, layers, masks) =>
                    _reference = colliderObject.Reference;
    }
}
#endif
