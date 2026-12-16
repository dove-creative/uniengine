using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Landscaping
{
    public class LandscapeSpatial3D : ILandscapeSpatial<Vector3>
    {
        // Front
        public CollisionSpace3D Space { get; }
        CollisionSpace<Vector3> ILandscapeSpatial<Vector3>.Space => Space;
        public SpatialQueryFilter Filter { get; }


        // Content
        public LandscapeSpatial3D(CollisionSpace3D space, SpatialQueryFilter? filter = null)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            Filter = filter ?? SpatialQueryFilter.Default;
        }

        public IReadOnlyList<ColliderHandle<Vector3>> FindNearby(Vector3 point, float radius) =>
            Space.OverlapSphere(point, radius, Filter);
    }
}
