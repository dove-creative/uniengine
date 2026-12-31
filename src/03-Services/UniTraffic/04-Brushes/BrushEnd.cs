using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.UniTraffic
{
    // Where a road starts or ends: at a point, or beside another road, where it goes on with some of its lanes. It can
    // branch off an end of that road, which lies at a point of its own, or come to the lanes somewhere in between.
    internal readonly struct BrushEnd
    {
        // Front --------------------
        // The end of the line of the road.
        public INode<Vector2> Node { get; }
        // Where it meets other roads. It is the same as the Node for a road that does not branch off an end.
        public INode<Vector2> Point { get; }

        // Other road
        public bool IsBranch => Source != null && _place == null;
        // Whether the other road goes on there on both sides.
        public bool IsBeside => _place != null;
        // The other road, and the end of it that lies at the Point.
        public RoadLine Source { get; }
        public SpineSide SourceSide { get; }
        // To the right of that road.
        public float Side { get; }

        // Internal
        // How far a point may lie before the end of a road and still be there.
        internal const float EndTolerance = 0.001f;
        private readonly Location? _place;


        // Content --------------------
        public BrushEnd(INode<Vector2> node)
        {
            (Node, Point, Source, SourceSide, Side, _place) = (node, node, null, default, 0f, null);
            if (node is not LanePoint { Line: { From: not null, To: not null } line } beside) return;

            (Source, Side) = (line, beside.Side);
            var along = beside.Location.ToDistance(line.Length);
            var isStart = along <= EndTolerance;
            // One that the road does not reach any more has lost its place, and is not at the end.
            if (!isStart && !(MathF.Abs(line.Length - along) <= EndTolerance))
            {
                _place = beside.Location;
                return;
            }

            (Point, SourceSide) = isStart ? (line.From, SpineSide.Start) : (line.To, SpineSide.End);
        }

        // One that branches off, but is not there yet.
        public BrushEnd(INode<Vector2> point, RoadLine source, SpineSide sourceSide, float side) :
            this(null, point, source, sourceSide, side, null) { }

        // One that comes to the lanes at a distance along the other road.
        public BrushEnd(INode<Vector2> point, RoadLine source, float along, float side) :
            this(point, point, source, default, side, new Location(along)) { }

        private BrushEnd(INode<Vector2> node, INode<Vector2> point, RoadLine source, SpineSide sourceSide, float side,
            Location? place) =>
            (Node, Point, Source, SourceSide, Side, _place) = (node, point, source, sourceSide, side, place);

        // How far along the other road it lies when that one is so long.
        public float GetAlong(float length) => _place.Value.ToDistance(length);

        // The other road is not there any more.
        public BrushEnd GoAlone() => new(Node, Node, null, default, 0f, null);

        public bool IsSame(BrushEnd other) => Node == other.Node && Point == other.Point && Source == other.Source
            && SourceSide == other.SourceSide && Side == other.Side && IsBeside == other.IsBeside;
    }
}
