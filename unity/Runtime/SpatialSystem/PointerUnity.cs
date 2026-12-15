using System;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class PointerUnity<TPosition> : Pointer<TPosition>
    {
        public U.Camera Camera { get; }


        public PointerUnity(U.Camera camera, SpatialQueryFilter? filter = null)
            : base(Projection(camera), filter) => Camera = camera;

        private static Func<N.Vector2, ScreenRayProjection?> Projection(U.Camera camera)
        {
            if (!camera) throw new ArgumentNullException(nameof(camera));
            return point => UnityScreenProjection.Project(camera, point);
        }
    }
}
