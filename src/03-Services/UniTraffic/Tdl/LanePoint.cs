using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem.Planar;

namespace BlackThunder.UniTraffic
{
    // A point that stays beside a road, such as in the middle of one of its lanes. A road that starts there branches
    // off and goes on with these lanes.
    internal class LanePoint : SegmentPin
    {
        // Front
        public RoadLine Line => (RoadLine)AnchorSegment;
        // To the right of the road.
        public float Side { get; }


        // Content
        public LanePoint(RoadLine line, Location location, float side)
        {
            Side = side;
            Connect(line, location);
        }

        protected override bool TryFindPosition(out Vector2 position)
        {
            var isThere = base.TryFindPosition(out position);
            if (isThere) position = GetPosition(Line.Shape);
            return isThere;
        }

        // As if the road lay like that.
        public Vector2 GetPosition(RoadShape shape) => shape.GetPosition(Location.ToDistance(shape.Length), Side);
    }
}
