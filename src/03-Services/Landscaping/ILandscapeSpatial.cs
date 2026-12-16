using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Landscaping
{
    public interface ILandscapeSpatial<P>
    {
        CollisionSpace<P> Space { get; }
        IReadOnlyList<ColliderHandle<P>> FindNearby(P point, float radius);
    }
}
