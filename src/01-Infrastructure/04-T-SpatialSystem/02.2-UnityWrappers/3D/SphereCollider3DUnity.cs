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


        internal SphereCollider3DUnity(CollisionSpace<Vector3> space, ColliderHandle3DUnity handle, object subject,
            ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
            : base(space, handle,
                UnityBindingUtility.Property<float>(
                    () => Native(handle.Reference).radius,
                    value => Native(handle.Reference).radius = value),
                UnityBindingUtility.Property<N.Vector3>(
                    () => UnityBindingUtility.Common(Native(handle.Reference).center),
                    value => Native(handle.Reference).center = UnityBindingUtility.Native(value)), subject,
                        callbacks, layers, masks) =>
                    _reference = handle.Reference;
    }
}
#endif
