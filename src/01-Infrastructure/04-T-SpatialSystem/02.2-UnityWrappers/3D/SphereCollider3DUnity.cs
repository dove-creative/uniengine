#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class SphereCollider3DUnity : SphereCollider3D
    {
        public U.SphereCollider Source { get { ThrowIfInvalid(); return (U.SphereCollider)_reference.Value; } }
        private readonly UnityObjectReference _reference;

        private static U.SphereCollider Native(UnityObjectReference reference) => (U.SphereCollider)reference.Value;


        internal SphereCollider3DUnity(CollisionSpace<Vector3> space, ColliderObject3DUnity colliderObject,
            object subject, ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
            : base(space, colliderObject,
                UnityBindingUtility.Property<float>(
                    () => Native(colliderObject.Reference).radius,
                    value => Native(colliderObject.Reference).radius = value),
                UnityBindingUtility.Property<N.Vector3>(
                    () => UnityBindingUtility.Common(Native(colliderObject.Reference).center),
                    value => Native(colliderObject.Reference).center = UnityBindingUtility.Native(value)), subject,
                        callbacks, layers, masks) =>
                    _reference = colliderObject.Reference;
    }
}
#endif
