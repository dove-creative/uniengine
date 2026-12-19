using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mathematics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// The meshes of a road along a baseline on the ground: the pavement, its zones and the painted lines. Every border
    /// of the table becomes a segment beside the baseline, so that everything follows when the baseline moves. The
    /// table is read once, and an edited one needs another RoadMesh.
    /// </summary>
    public class RoadMesh : IDisposable
    {
        // Front
        public Road Road { get; }
        /// <summary>
        /// The segment or route that the road follows. It does not belong to the RoadMesh.
        /// </summary>
        public ISegment<Vector2, float> Baseline { get; }
        /// <summary>
        /// What LineCraft made. The material of each Shape and Surface is a RoadMaterial. Changes of several Nodes of
        /// the baseline can be grouped by its Edit.
        /// </summary>
        public Structure Structure { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        // The longest way between two bends of a border, and the number of them that a diagonal has at least. With them
        // a soft curve is nowhere farther from its shape than a 300th of a lane.
        private const float HingeGap = 0.5f;
        private const int DiagonalParts = 16;
        private const float LengthTolerance = 0.00001f;
        private readonly RoadShaper _shaper;
        private readonly List<Node> _nodes = new();
        // The Nodes where borders meet, at a place along the road and on a line between its rows.
        private readonly Dictionary<(float Distance, int Line), Node> _crossings = new();
        private readonly List<PolySegment> _segments = new();
        private readonly List<Way> _ways = new();
        private readonly List<Route> _routes = new();
        private readonly List<Line> _lines = new();

        // A border of the table and its segment on the ground.
        private class Way
        {
            public Border Border;
            public float From;
            public PolySegment Segment;
            public bool IsDiagonal;
        }


        // Content --------------------
        // Construction
        /// <summary>
        /// Makes the meshes in a Model. The baseline has to be as long as the road, and no transition of the road may
        /// be shorter than about a 50,000th of it. When the baseline gets shorter later, what does not fit on it any
        /// more has no mesh until it is long enough again.
        /// </summary>
        public RoadMesh(Model model, Road road, ISegment<Vector2, float> baseline)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (model.IsDisposed) throw new ObjectDisposedException(nameof(Model));
            Road = road ?? throw new ArgumentNullException(nameof(road));
            Baseline = baseline ?? throw new ArgumentNullException(nameof(baseline));
            if (baseline.IsDisposed) throw new ArgumentException("The baseline is disposed.", nameof(baseline));
            var tolerance = Math.Max(UniMath.Epsilon, Math.Min(road.Length, baseline.Length) * LengthTolerance);
            if (!(Math.Abs(baseline.Length - road.Length) <= tolerance))
                throw new ArgumentException(
                    $"The baseline is {baseline.Length} long and the road {road.Length}.", nameof(baseline));
            var borders = road.Borders;
            var places = MergePlaces(borders, tolerance * 2f);
            if (borders.Any(border => places[border.From] == places[border.To] && IsDiagonal(border)))
                throw new ArgumentException("A transition is too short for the length of the road.", nameof(road));

            _shaper = new RoadShaper(baseline);
            foreach (var border in borders.Where(border => places[border.From] < places[border.To]))
                _ways.Add(CreateWay(border, places[border.From], places[border.To]));
            var rule = CreateRule();
            _shaper.Structure = Structure = new Structure(model, rule, _lines.ToArray());

            _shaper.EventHub.Connect(this).OnDisposing(Dispose);
            Structure.EventHub.Connect(this).OnDisposing(Dispose);
        }

        // Segments --------------------
        // The rows are cut apart from each other, so two cuts can lie nearer than a segment can be long. They become
        // one at the place of the first one.
        private static Dictionary<float, float> MergePlaces(IReadOnlyList<Border> borders, float gap)
        {
            var places = new Dictionary<float, float>();
            var last = 0f;

            foreach (var place in borders.SelectMany(border => new[] { border.From, border.To }).OrderBy(each => each))
            {
                if (place - last > gap) last = place;
                places[place] = last;
            }

            return places;
        }

        private bool IsDiagonal(Border border) => FindLine(border, border.From) != FindLine(border, border.To);

        private int FindLine(Border border, float distance) => Road.FindLine(border.GetOffset(distance));

        // Borders that meet share a Node there, which the shaper puts to its place.
        private Way CreateWay(Border border, float from, float to)
        {
            var (start, end) = (FindLine(border, border.From), FindLine(border, border.To));
            var segment = CreateSegment(
                (GetNode(from, start), from, Road.GetLine(start)),
                (GetNode(to, end), to, Road.GetLine(end)),
                border.Cap);

            return new Way { Border = border, From = from, Segment = segment, IsDiagonal = start != end };
        }

        private PolySegment CreateSegment(
            (Node Node, float Distance, float Side) from, (Node Node, float Distance, float Side) to, Cap cap)
        {
            var segment = new PolySegment(from.Node, to.Node, _shaper);
            segment.Values[ShaperValues.TargetSegmentLength] = from.Side == to.Side
                ? HingeGap
                : Math.Min(HingeGap, (to.Distance - from.Distance) / DiagonalParts);
            segment.Values[OffsetShaper.Smooth] = cap == Cap.Smooth ? 1f : 0f;
            (segment.Values[OffsetShaper.From], segment.Values[OffsetShaper.To]) = (from.Distance, to.Distance);
            (segment.Values[OffsetShaper.FromSide], segment.Values[OffsetShaper.ToSide]) = (from.Side, to.Side);
            _segments.Add(segment);

            return segment;
        }

        private Node GetNode(float distance, int line)
        {
            if (!_crossings.TryGetValue((distance, line), out var node))
                _crossings.Add((distance, line), node = CreateNode());
            return node;
        }

        private Node CreateNode()
        {
            var node = new Node();
            _nodes.Add(node);
            return node;
        }

        // Lines --------------------
        private RoadRule CreateRule()
        {
            // The part of the baseline that the road takes, which is there as soon as all borders are.
            var baseline = new Line(
                CreateSegment((CreateNode(), 0f, 0f), (CreateNode(), Road.Length, 0f), Cap.Linear));
            _lines.Add(baseline);

            // Empty pieces lie only at the outsides, so the pavement has one line along each of its sides.
            var pavement = (
                Left: CreateLines(way => way.Border.Left == null).Single(),
                Right: CreateLines(way => way.Border.Right == null).Single());
            var zones = FindZones().Select(zone => (
                CreateLines(way => zone.Contains(way.Border.Right)).Single(),
                CreateLines(way => zone.Contains(way.Border.Left)).Single())).ToArray();
            var dashed = CreateLines(way => way.Border.Kind == LineKind.Dashed);
            // The center line and what goes along a zone, apart from the outer sides.
            var yellow = CreateLines(way =>
                way.Border.Kind != LineKind.Dashed && way.Border.Left != null && way.Border.Right != null);

            return new RoadRule(baseline, pavement, zones, dashed, yellow);
        }

        // Makes one line of all the ways that go on into each other. Where the line splits, it goes on along the row.
        private Line[] CreateLines(Func<Way, bool> isPart)
        {
            var chains = new List<List<Way>>();

            foreach (var way in _ways.Where(isPart).OrderBy(way => way.From).ThenBy(way => way.IsDiagonal))
            {
                var chain = chains.Where(chain => chain[chain.Count - 1].Segment.To == way.Segment.From)
                    .OrderBy(chain => chain[chain.Count - 1].IsDiagonal != way.IsDiagonal).FirstOrDefault();
                if (chain == null) chains.Add(chain = new List<Way>());
                chain.Add(way);
            }

            return chains.Select(CreateLine).ToArray();
        }

        private Line CreateLine(List<Way> ways)
        {
            var route = new Route();
            _routes.Add(route);
            foreach (var way in ways) route.Append(new SegmentView(way.Segment, true));
            var line = new Line(route);
            _lines.Add(line);

            return line;
        }

        // The pieces of each zone, which go on into each other.
        private IEnumerable<HashSet<Piece>> FindZones() => _ways
            .SelectMany(way => new[] { way.Border.Left, way.Border.Right })
            .Where(piece => piece?.Kind == PieceKind.Zone)
            .Distinct()
            .GroupBy(piece =>
            {
                while (piece.Previous != null) piece = piece.Previous;
                return piece;
            })
            .Select(zone => zone.ToHashSet());

        // Lifetime --------------------
        /// <summary>
        /// Takes the meshes out of the Model. The baseline stays. It also ends together with the baseline or the Model.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            Structure.Dispose();
            foreach (var line in _lines) line.Dispose();
            foreach (var route in _routes) route.Dispose();
            foreach (var segment in _segments) segment.Dispose();
            foreach (var node in _nodes) node.Dispose();
            _shaper.Dispose();
        }
    }

    /// <summary>
    /// The material numbers of the meshes of a road. V goes along the road and U across it, both as long as they are.
    /// </summary>
    public enum RoadMaterial
    {
        Pavement,
        /// <summary>
        /// The area of a zone, such as a hatching.
        /// </summary>
        Zone,
        /// <summary>
        /// A solid line at an outer side of the road.
        /// </summary>
        White,
        /// <summary>
        /// A line between lanes that go the same way. Its mesh has no gaps, so its texture has to make them.
        /// </summary>
        WhiteDashed,
        /// <summary>
        /// The center line, and the solid lines along a zone.
        /// </summary>
        Yellow,
    }
}
