using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;

namespace BlackThunder.UniTraffic
{
    // The plane of GDL with the two kinds that TDL adds to it.
    internal class TdlSpace : PlanarGdlSpace
    {
        // Front
        // The curve that is drawn with a single handle.
        public const string Quadratic = "quadratic";
        public RoadKind Road { get; }
        public override IReadOnlyList<GdlValueKind> ValueKinds { get; }
        public override IReadOnlyList<GdlLineKind<Vector2>> LineKinds { get; }
        public override bool HasSides => true;


        // Content
        public TdlSpace(RoadNetwork network)
        {
            Road = new RoadKind(network);
            (ValueKinds, LineKinds) = (new[] { Road.ValueKind }, new[] { Road });
        }

        // DEFINE point p ON a AT 0 FROM last SIDE 4.5
        // Only a road has lanes on its sides.
        public override bool TryAttachPoint(
            IReadOnlySegment<Vector2> line, Location location, float side, out INode<Vector2> point)
        {
            point = line is RoadLine road ? new LanePoint(road, location, side) : null;
            return point != null;
        }
    }

    // DEFINE template two AS (-1.5b, 1.5f) WIDTH 3 SHOULDER 1
    // Each lane has the place of its middle, to the right of the Spine, and b when its vehicles drive back.
    internal class TemplateKind : GdlValueKind
    {
        // Front
        public override IReadOnlyCollection<string> Keywords { get; } = new[] { Width, Shoulder };

        // Internal
        private const string Width = "WIDTH";
        private const string Shoulder = "SHOULDER";
        private const string Forward = "f";
        private const string Backward = "b";


        // Content --------------------
        public TemplateKind() : base("template") { }

        public override bool Includes(object thing) => thing is Template;

        public override object Read(SentenceReader reader)
        {
            var start = reader.Next;
            var lanes = new List<(float Side, LaneDirection Direction)>();
            reader.Take("(");
            do
            {
                var side = reader.TakeNumber();
                var isBack = reader.TryTakeName(Backward);
                if (!isBack) reader.TryTakeName(Forward);
                lanes.Add((side, isBack ? LaneDirection.Backward : LaneDirection.Forward));
            }
            while (reader.TryTake(","));
            reader.Take(")");

            var place = reader.Next;
            reader.Take(Width);
            var widths = new List<float>();
            do
            {
                if (reader.Next.TryGetNumber(out var width) && width <= 0f)
                    throw reader.Next.Fail("A lane is wider than nothing.");
                widths.Add(reader.TakeNumber());
            }
            while (reader.TryTake(","));
            if (widths.Count != 1 && widths.Count != lanes.Count)
                throw place.Fail(
                    $"There are {widths.Count} widths for {lanes.Count} lanes. One width is for all of them.");

            var shoulder = 0f;
            if (reader.TryTake(Shoulder))
            {
                var token = reader.Next;
                shoulder = reader.TakeNumber();
                if (shoulder < 0f) throw token.Fail("A shoulder is not narrower than nothing.");
            }

            try
            {
                return new Template(shoulder, lanes.Select((lane, i) =>
                    new LaneData(lane.Side, lane.Direction, widths[widths.Count == 1 ? 0 : i])).ToArray());
            }
            catch (ArgumentException)
            {
                throw start.Fail("Two lanes would overlap.");
            }
        }

        public override string Write(object value) => Write((Template)value);

        public static string Write(Template template)
        {
            var lanes = template.Lanes.Select(lane => SentenceNumber.Write(lane.DeltaPosition)
                + (lane.Direction == LaneDirection.Forward ? Forward : Backward));
            var widths = template.Lanes.Select(lane => lane.Width).ToArray();
            var written = (widths.Distinct().Count() == 1 ? widths.Take(1) : widths).Select(SentenceNumber.Write);
            var shoulder = template.Shoulder == 0f ? "" : $" {Shoulder} {SentenceNumber.Write(template.Shoulder)}";

            return $"({string.Join(", ", lanes)}) {Width} {string.Join(", ", written)}{shoulder}";
        }
    }

    // DEFINE road a FROM p, q WITH two[, quadratic((20, 10))]
    internal class RoadKind : GdlLineKind<Vector2>
    {
        // Internal
        private readonly RoadNetwork _network;


        // Content
        public RoadKind(RoadNetwork network) : base("road", new TemplateKind()) => _network = network;

        public override bool TryCreateLine(
            INode<Vector2> from, INode<Vector2> to, object value, out IReadOnlySegment<Vector2> line)
        {
            line = null;
            if (from is not INode start || to is not INode end) return false;

            var road = new RoadLine(start, end, (Template)value);
            _network.Add(road);
            line = road;
            return true;
        }

        public override bool Includes(IReadOnlySegment<Vector2> line) => line is RoadLine;
        public override object GetValue(IReadOnlySegment<Vector2> line) => ((RoadLine)line).GetTemplate();
        public override void Split(IReadOnlySegment<Vector2> front, IReadOnlySegment<Vector2> back) =>
            _network.PutBehind((RoadLine)front, (RoadLine)back);
        public override void Replace(IReadOnlySegment<Vector2> line, IReadOnlySegment<Vector2> made) =>
            _network.PutInPlace((RoadLine)line, (RoadLine)made);

        // Only the Junction goes with its point, and each road ends where it has begun.
        public override bool TryFindEnd(IReadOnlySegment<Vector2> line, INode<Vector2> dropped, out Vector2 place)
        {
            place = _network.FindEnd((RoadLine)line, dropped);
            return true;
        }
    }
}
