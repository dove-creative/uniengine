using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Landscaping
{
    public class LandscapeSpatial2D : ILandscapeSpatial<Vector2>
    {
        // Front
        public CollisionSpace2D Space { get; }
        CollisionSpace<Vector2> ILandscapeSpatial<Vector2>.Space => Space;
        public SpatialQueryFilter Filter { get; }


        // Content
        public LandscapeSpatial2D(CollisionSpace2D space, SpatialQueryFilter? filter = null)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            Filter = filter ?? SpatialQueryFilter.Default;
        }

        public IReadOnlyList<ColliderHandle<Vector2>> FindNearby(Vector2 point, float radius) =>
            Space.OverlapCircle(point, radius, Filter);
    }
}
