using System.Numerics;
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    public class RectangularSelector2DUnity : RectangularSelector, IRectangularSelector2D
    {
        public CollisionSpace<Vector2> Space { get; }
        public U.Camera Camera { get; }


        public RectangularSelector2DUnity(CollisionSpace<Vector2> space, U.Camera camera)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            if (!(space.Agency is CollisionAgency2DUnity))
                throw new ArgumentException("A Unity collision agency is required.", nameof(space));
            Camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
        }

        protected override IEnumerable<ColliderHandle> FindCandidates()
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            UnityScreenProjection.RequireCamera(Camera);
            var agency = Space.Agency;
            if (agency == null) yield break;
            foreach (var colliderObject in agency.ColliderObjects)
            {
                if (!(colliderObject is ColliderObject2DUnity unity) || !unity.IsValid) continue;
                var handle = Space.FindCollider(unity);
                if (!Allows(handle)) continue;
                var source = unity.Source;
                if (!source.enabled || !source.gameObject.activeInHierarchy) continue;
                if (UnitySelectionProjection.Overlaps(Camera, Start, End, Flatten(source.bounds)))
                    yield return handle;
            }
        }

        // A 2D space has no depth, so only the XY range on the Z = 0 plane is projected.
        private U.Bounds Flatten(U.Bounds bounds) =>
            new(new U.Vector3(bounds.center.x, bounds.center.y, 0f), new U.Vector3(bounds.size.x, bounds.size.y, 0f));
    }
}
