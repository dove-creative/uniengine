using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Finds the roads in a rectangle on the ground. A road is only selected as a whole, so all of its colliders are
    /// found when the rectangle touches one of them, or when it encloses all of them while IsEnclosing is on. Other
    /// things in the same space are left out.
    /// </summary>
    public class RoadSelector : RectangularSelector2D
    {
        // Front
        public RoadColliders Roads { get; }


        // Content
        public RoadSelector(RoadColliders roads)
            : base(roads?.Space ?? throw new ArgumentNullException(nameof(roads))) => Roads = roads;

        public override IReadOnlyList<ColliderHandle> Select()
        {
            var found = new HashSet<ColliderHandle>(base.Select());
            return Distinct(found.Select(handle => handle.Subject).OfType<Avenue>().Distinct().Select(Roads.Find)
                .Where(boxes => !IsEnclosing || boxes.All(found.Contains)).SelectMany(boxes => boxes));
        }
    }
}
