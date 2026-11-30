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


        internal CapsuleCollider3DUnity(CollisionSpace<Vector3> space, ColliderHandle3DUnity handle, object subject,
            ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
            : base(space, handle,
                UnityBindingUtility.Property<float>(
                    () => Native(handle.Reference).radius,
                    value => Native(handle.Reference).radius = value),
                UnityBindingUtility.Property<float>(
                    () => Native(handle.Reference).height,
                    value => Native(handle.Reference).height = value),
                UnityBindingUtility.Property<N.Vector3>(
                    () => UnityBindingUtility.Common(Native(handle.Reference).center),
                    value => Native(handle.Reference).center = UnityBindingUtility.Native(value)),
                UnityBindingUtility.Property<CapsuleDirection3D>(
                    () => (CapsuleDirection3D)Native(handle.Reference).direction,
                    value => Native(handle.Reference).direction = (int)value), subject, callbacks, layers, masks) =>
                    _reference = handle.Reference;
    }
}
#endif
