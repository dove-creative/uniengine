#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    public class RaySelector3DUnity : RaySelector<Vector3>, IRaySelector3D
    {
        public CollisionSpace<Vector3> Space { get; }
        public U.Camera Camera { get; }
        protected override object QueryIdentity => (base.QueryIdentity, UnitySelectionProjection.Identity(Camera));


        public RaySelector3DUnity(CollisionSpace<Vector3> space, U.Camera camera)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            if (!(space.Agency is CollisionAgency3DUnity))
                throw new ArgumentException("A Unity collision agency is required.", nameof(space));
            Camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
        }

        protected override IEnumerable<SpatialRaycastHit<Vector3>> FindHits()
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            if (!UnitySelectionProjection.Ray(Camera, ScreenPosition, out var ray, out var distance)) yield break;
            var origin = new N.Vector3(ray.origin.x, ray.origin.y, ray.origin.z);
            var direction = new N.Vector3(ray.direction.x, ray.direction.y, ray.direction.z);
            foreach (var hit in Space.RaycastAll(origin, direction, distance))
                if (Allows(hit.Collider)) yield return hit;
        }
    }
}
#endif
