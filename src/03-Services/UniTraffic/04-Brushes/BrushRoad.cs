using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem.Planar;

namespace BlackThunder.UniTraffic
{
    // The road on a line. The line goes from point to point, and the Avenue lies on what the Junctions there leave of
    // it. When the line is dropped, the road waits without a shape until it comes back or is disposed.
    internal class BrushRoad
    {
        // Front --------------------
        public RoadLine Line { get; }
        public Avenue Avenue { get; }
        // Where the road was joined last. The line can end somewhere else in the meantime.
        public BrushEnd From { get; private set; }
        public BrushEnd To { get; private set; }
        public bool HasChanged => !From.IsSame(new BrushEnd(Line.From)) || !To.IsSame(new BrushEnd(Line.To))
            || !Line.Shape.IsSame(_shape);
        // How the line lies, or how it did as long as it had both ends.
        public RoadShape Shape => Line.From != null && Line.To != null ? Line.Shape : _shape;
        // Whether the line is another curve now, wherever its ends are.
        public bool HasBent => !Line.Shape.HasSameBend(_shape);

        // Whether it can be divided: all lanes go straight on from one end to the other. A Junction can have a part.
        public bool IsPlain => Avenue.Lanes.Count > 0 && Avenue.Rows.All(row =>
        {
            var ways = row.Select(Avenue.GetWay).ToArray();
            return ways.Min(way => way.From.Along) == 0f && ways.Max(way => way.To.Along) == Avenue.Spine.Length
                && ways.All(way => way.From.Side == ways[0].From.Side && way.To.Side == ways[0].From.Side);
        });

        // Internal
        private readonly Clip _clip;
        private readonly SegmentPin _start;
        private readonly SegmentPin _end;
        // How the line lay then.
        private RoadShape _shape;


        // Content --------------------
        public BrushRoad(RoadLine line)
        {
            Line = line;
            (_start, _end) = (
                new SegmentPin(line, CreateLocation(SpineSide.Start, 0f)),
                new SegmentPin(line, CreateLocation(SpineSide.End, 0f)));
            _clip = new Clip(_start, _end);
            Avenue = new Avenue(_clip) { Shoulder = line.Template.Shoulder };
            foreach (var lane in line.Template.Lanes) Avenue.AddLane(lane.Direction, lane.DeltaPosition, lane.Width);
            Follow();
        }

        // Line --------------------
        public bool LiesOn(IReadOnlySegment<Vector2> line) => line != null && (line == Line || line == _clip);

        // The nearest place on the line.
        public Vector2 GetNearest(Vector2 position)
        {
            if (!Line.Shape.IsStraight) return Line.Shape.GetPosition(Measure(position));
            var (start, way) = (Line.From.Position, Line.To.Position - Line.From.Position);
            return start + way * Math.Clamp(Vector2.Dot(position - start, way) / way.LengthSquared(), 0f, 1f);
        }

        // How far along the line a place on it lies.
        public float Measure(Vector2 position)
        {
            var shape = Line.Shape;
            return shape.IsStraight ? Vector2.Distance(shape.From, position) : shape.Measure(position);
        }

        // Takes over what the line is now.
        public void Follow() =>
            (From, To, _shape) = (new BrushEnd(Line.From), new BrushEnd(Line.To), Line.Shape);

        public bool HasMoved(INode<Vector2> node) => node == From.Node && node.Position != _shape.From
            || node == To.Node && node.Position != _shape.To;

        // How much of the line is left out at a point.
        public float GetCut(SpineSide side) => GetPin(side).Location.Value;
        public void SetCut(SpineSide side, float cut)
        {
            if (cut != GetCut(side)) GetPin(side).Location = CreateLocation(side, cut);
        }

        private SegmentPin GetPin(SpineSide side) => side == SpineSide.Start ? _start : _end;

        private static Location CreateLocation(SpineSide side, float cut) =>
            new(cut, LocationKind.Distance, side == SpineSide.Start);

        // Lifetime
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
