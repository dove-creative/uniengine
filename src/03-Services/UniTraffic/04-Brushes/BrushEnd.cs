using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.UniTraffic
{
    // Where a road starts or ends: at a point, or beside it, where it branches off another road that ends at the point
    // and goes on with some of its lanes.
    internal readonly struct BrushEnd
    {
        // Front --------------------
        // The end of the line of the road.
        public INode<Vector2> Node { get; }
        // Where it meets other roads. It is the same as the Node for a road that does not branch off.
        public INode<Vector2> Point { get; }

        // Branch
        public bool IsBranch => Source != null;
        // The road that it branches off, and the end of it that lies at the Point.
        public RoadLine Source { get; }
        public SpineSide SourceSide { get; }
        // To the right of that road.
        public float Side { get; }

        // Internal
        // How far a point may lie before the end of a road and still be there.
        private const float EndTolerance = 0.001f;


        // Content --------------------
        // A point beside a road that goes on there on both sides is only that point.
        public BrushEnd(INode<Vector2> node)
        {
            (Node, Point, Source, SourceSide, Side) = (node, node, null, default, 0f);
            if (node is not LanePoint { Line: { From: not null, To: not null } line } beside) return;

            var along = beside.Location.ToDistance(line.Length);
            var isStart = along <= EndTolerance;
            if (!isStart && !(line.Length - along <= EndTolerance)) return;
            (Point, Source, Side) = (isStart ? line.From : line.To, line, beside.Side);
            SourceSide = isStart ? SpineSide.Start : SpineSide.End;
        }

        // One that branches off, but is not there yet.
        public BrushEnd(INode<Vector2> point, RoadLine source, SpineSide sourceSide, float side) :
            this(null, point, source, sourceSide, side) { }

        private BrushEnd(
            INode<Vector2> node, INode<Vector2> point, RoadLine source, SpineSide sourceSide, float side) =>
            (Node, Point, Source, SourceSide, Side) = (node, point, source, sourceSide, side);

        // The road that it branches off is not there any more.
        public BrushEnd GoAlone() => new(Node, Node, null, default, 0f);

        public bool IsSame(BrushEnd other) => Node == other.Node && Point == other.Point && Source == other.Source
            && SourceSide == other.SourceSide && Side == other.Side;

        // The place of the Node while the points lie somewhere else.
        public static Vector2 GetPlace(INode<Vector2> node, Func<INode<Vector2>, Vector2> getPlace) =>
            node is LanePoint { Line: { From: not null, To: not null } line } beside
                ? beside.GetPosition(getPlace(line.From), getPlace(line.To)) : node.Position;
    }
}
