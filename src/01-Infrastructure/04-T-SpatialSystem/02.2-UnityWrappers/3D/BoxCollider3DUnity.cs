#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class BoxCollider3DUnity : BoxCollider3D
    {
        public U.BoxCollider Source { get { ThrowIfInvalid(); return (U.BoxCollider)_reference.Value; } }
        private readonly UnityObjectReference _reference;

        private static U.BoxCollider Native(UnityObjectReference reference) => (U.BoxCollider)reference.Value;


        internal BoxCollider3DUnity(CollisionSpace<Vector3> space, ColliderHandle3DUnity handle, object subject,
            ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
            : base(space, handle,
                UnityBindingUtility.Property<N.Vector3>(
                    () => UnityBindingUtility.Common(Native(handle.Reference).size),
                    value => Native(handle.Reference).size = UnityBindingUtility.Native(value)),
                UnityBindingUtility.Property<N.Vector3>(
                    () => UnityBindingUtility.Common(Native(handle.Reference).center),
                    value => Native(handle.Reference).center = UnityBindingUtility.Native(value)), subject,
                        callbacks, layers, masks) =>
                    _reference = handle.Reference;
    }
}
#endif
