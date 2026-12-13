#if UNITY_2022_3_OR_NEWER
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
            UnitySelectionProjection.RequireCamera(Camera);
            foreach (var colliderObject in Space.Agency.ColliderObjects)
            {
                if (!(colliderObject is ColliderObject2DUnity unity) || !unity.IsValid || !Allows(unity.Handle))
                    continue;
                var source = unity.Source;
                if (!source.enabled || !source.gameObject.activeInHierarchy) continue;
                if (UnitySelectionProjection.Overlaps(Camera, Start, End, source.bounds))
                    yield return unity.Handle;
            }
        }
    }
}
#endif
