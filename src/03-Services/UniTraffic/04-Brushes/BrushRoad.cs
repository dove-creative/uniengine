using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniTraffic
{
    // A road of a Brush. The line goes from point to point, and the Avenue lies on what the Junctions there leave of
    // it.
    internal class BrushRoad
    {
        // Front --------------------
        public Avenue Avenue { get; }
        // Points, which are still known when the line has ended.
        public INode<Vector2> From { get; }
        public INode<Vector2> To { get; private set; }

        // Whether it can be divided: all lanes go straight on from one end to the other.
        public bool IsPlain => Avenue.Spine.IsFit && Avenue.Lanes.Count > 0
            && Avenue.Lanes.Select(Avenue.GetWay).All(way =>
                way.From.Along == 0f && way.To.Along == Avenue.Spine.Length && way.From.Side == way.To.Side);

        // Internal
        private readonly Segment _line;
        private readonly Clip _clip;
        private readonly SegmentPin _start;
        private readonly SegmentPin _end;


        // Content --------------------
        public BrushRoad(Segment line, Template template)
        {
            (_line, From, To) = (line, line.From, line.To);
            (_start, _end) = (
                new SegmentPin(line, CreateLocation(SpineSide.Start, 0f)),
                new SegmentPin(line, CreateLocation(SpineSide.End, 0f)));
            _clip = new Clip(_start, _end);
            Avenue = new Avenue(_clip) { Shoulder = template.Shoulder };
            foreach (var lane in template.Lanes) Avenue.AddLane(lane.Direction, lane.DeltaPosition, lane.Width);
        }

        // Line
        public bool LiesOn(IReadOnlySegment<Vector2> line) => line != null && (line == _line || line == _clip);

        // The nearest place on the line.
        public Vector2 GetNearest(Vector2 position)
        {
            var (start, way) = (From.Position, To.Position - From.Position);
            return start + way * Math.Clamp(Vector2.Dot(position - start, way) / way.LengthSquared(), 0f, 1f);
        }

        // How much of the line is left out at a point.
        public float GetCut(SpineSide side) => GetPin(side).Location.Value;
        public void SetCut(SpineSide side, float cut) => GetPin(side).Location = CreateLocation(side, cut);

        private SegmentPin GetPin(SpineSide side) => side == SpineSide.Start ? _start : _end;

        private static Location CreateLocation(SpineSide side, float cut) =>
            new(cut, LocationKind.Distance, side == SpineSide.Start);

        // Ends at a point on its line from now on. The returned road goes on from there. It is of the same kind and
        // has a line of its own.
        public BrushRoad Divide(INode<Vector2> point)
        {
            var template = new Template(Avenue.Shoulder, Avenue.Lanes.Select(lane => new LaneData(
                Avenue.GetWay(lane).From.Side, Avenue.GetDirection(lane), lane.Width)).ToArray());
            var far = To;
            SetCut(SpineSide.End, 0f);
            _line.DisconnectNode(ConnectionSide.To);
            _line.ConnectNode(ConnectionSide.To, (INode)point);
            To = point;

            return new BrushRoad(new Segment((INode)point, (INode)far), template);
        }

        // The line stays.
        public void Dispose()
        {
            Avenue.Dispose();
            _clip.Dispose();
            _start.Dispose();
            _end.Dispose();
        }
    }
}
