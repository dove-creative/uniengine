using System;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    public class PointerUnity<TPosition> : Pointer<TPosition>
    {
        public U.Camera Camera { get; }


        public PointerUnity(QueryManager<TPosition> manager, string name, U.Camera camera,
            SpatialQueryFilter? filter = null) : base(manager, name, Projection(camera), filter) => Camera = camera;

        private static Func<N.Vector2, ScreenProjection<TPosition>?> Projection(U.Camera camera)
        {
            if (!camera) throw new ArgumentNullException(nameof(camera));

            Delegate project;
            if (typeof(TPosition) == typeof(N.Vector2))
                project = new Func<N.Vector2, ScreenProjection<N.Vector2>?>(
                    position => UnityScreenProjection.Point(camera, position));
            else if (typeof(TPosition) == typeof(N.Vector3))
                project = new Func<N.Vector2, ScreenProjection<N.Vector3>?>(
                    position => UnityScreenProjection.Ray(camera, position));
            else throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");

            return (Func<N.Vector2, ScreenProjection<TPosition>?>)project;
        }
    }
}
