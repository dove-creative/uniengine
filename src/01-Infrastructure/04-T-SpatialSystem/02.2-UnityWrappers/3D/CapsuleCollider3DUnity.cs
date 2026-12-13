#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class CapsuleCollider3DUnity : CapsuleCollider3D
    {
        public U.CapsuleCollider Source { get { ThrowIfInvalid(); return (U.CapsuleCollider)_reference.Value; } }
        private readonly UnityObjectReference _reference;

        private static U.CapsuleCollider Native(UnityObjectReference reference) => (U.CapsuleCollider)reference.Value;


        internal CapsuleCollider3DUnity(CollisionSpace<Vector3> space, ColliderObject3DUnity colliderObject,
            object subject, ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
            : base(space, colliderObject,
                UnityBindingUtility.Property<float>(
                    () => Native(colliderObject.Reference).radius,
                    value => Native(colliderObject.Reference).radius = value),
                UnityBindingUtility.Property<float>(
                    () => Native(colliderObject.Reference).height,
                    value => Native(colliderObject.Reference).height = value),
                UnityBindingUtility.Property<N.Vector3>(
                    () => UnityBindingUtility.Common(Native(colliderObject.Reference).center),
                    value => Native(colliderObject.Reference).center = UnityBindingUtility.Native(value)),
                UnityBindingUtility.Property<CapsuleDirection3D>(
                    () => (CapsuleDirection3D)Native(colliderObject.Reference).direction,
                    value => Native(colliderObject.Reference).direction = (int)value),
                        subject, callbacks, layers, masks) =>
                    _reference = colliderObject.Reference;
    }
}
#endif
