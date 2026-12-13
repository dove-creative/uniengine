#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    public class RaySelector2DUnity : RaySelector<Vector2>, IRaySelector2D
    {
        public CollisionSpace<Vector2> Space { get; }
        public U.Camera Camera { get; }
        protected override object QueryIdentity => (base.QueryIdentity, UnitySelectionProjection.Identity(Camera));
        private U.RaycastHit2D[] _hits = new U.RaycastHit2D[16];


        public RaySelector2DUnity(CollisionSpace<Vector2> space, U.Camera camera)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            if (!(space.Agency is CollisionAgency2DUnity))
                throw new ArgumentException("A Unity collision agency is required.", nameof(space));
            Camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
        }

        protected override IEnumerable<SpatialRaycastHit<Vector2>> FindHits()
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            var result = new List<SpatialRaycastHit<Vector2>>();
            if (!UnitySelectionProjection.Ray(Camera, ScreenPosition, out var ray, out var distance))
                return Array.Empty<SpatialRaycastHit<Vector2>>();
            var scene = ((CollisionAgency2DUnity)Space.Agency).Source;
            int count;
            while ((count = scene.GetRayIntersection(ray, distance, _hits, ~0)) == _hits.Length)
                _hits = new U.RaycastHit2D[checked(_hits.Length * 2)];

            var registered = new Dictionary<U.Collider2D, ColliderHandle<Vector2>>();
            foreach (var colliderObject in Space.Agency.ColliderObjects)
                if (colliderObject is ColliderObject2DUnity unity && unity.IsValid && Allows(unity.Handle))
                    registered[unity.Source] = unity.Handle;
            for (var i = 0; i < count; i++)
                if (_hits[i].collider && registered.TryGetValue(_hits[i].collider, out var handle))
                    result.Add(new SpatialRaycastHit<Vector2>(handle,
                        new Vector2(_hits[i].point.x, _hits[i].point.y),
                        new Vector2(_hits[i].normal.x, _hits[i].normal.y), _hits[i].distance));
            Array.Clear(_hits, 0, _hits.Length);
            return result;
        }
    }
}
#endif
