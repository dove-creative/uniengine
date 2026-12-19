using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A road on the ground. Every border and every lane of the table becomes a segment beside a baseline, so that all
    /// of them follow when the baseline moves. The table is read once, and an edited one needs other RoadLines.
    /// </summary>
    public class RoadLines : IDisposable
    {
        // Front
        public Road Road { get; }
        /// <summary>
        /// The segment or route that the road follows. It does not belong to the RoadLines.
        /// </summary>
        public ISegment<Vector2, float> Baseline { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal --------------------
        // The part of the baseline that the road takes, which is there as soon as all borders are.
        internal PolySegment Axis { get; }
        internal IReadOnlyList<Way> Ways => _ways;
        // Across each zone that reaches an end of the road, with the road on the right.
        internal IReadOnlyList<LinearSegment> ZoneEnds => _zoneEnds;

        // A border of the table and its segment on the ground.
        internal class Way
        {
            public Border Border;
            public float From;
            public bool IsDiagonal;
            public PolySegment Segment;
            // Where the pavement ends beside an outer border.
            public PolySegment Edge;
        }

        // The longest way between two bends of a border, and the number of them that a diagonal has at least. With them
        // a soft curve is nowhere farther from its shape than a 300th of a lane.
        internal const float HingeGap = 0.5f;
        private const int DiagonalParts = 16;
        private const float LengthTolerance = 0.00001f;
        private readonly RoadShaper _shaper;
        // Where the cuts of the rows are on the ground, by their places in the table.
        private readonly Dictionary<float, float> _places;
        // The Nodes at a place along the road and an offset from its baseline. Segments that meet share one.
        private readonly Dictionary<(float Distance, float Offset), Node> _nodes = new();
        private readonly List<PolySegment> _segments = new();
        private readonly List<Way> _ways = new();
        private readonly List<LinearSegment> _zoneEnds = new();
        private readonly Dictionary<Piece, PolySegment> _paths = new();
        // What was made of the lines, which ends before them.
        private readonly List<IDisposable> _followers = new();


        // Content --------------------
        // Construction
        /// <summary>
        /// The baseline has to be as long as the road, and no transition of the road may be shorter than about a
        /// 50,000th of it. When the baseline gets shorter later, what does not fit on it any more has no shape until it
        /// is long enough again.
        /// </summary>
        public RoadLines(Road road, ISegment<Vector2, float> baseline)
        {
            Road = road ?? throw new ArgumentNullException(nameof(road));
            Baseline = baseline ?? throw new ArgumentNullException(nameof(baseline));
            if (baseline.IsDisposed) throw new ArgumentException("The baseline is disposed.", nameof(baseline));
            var tolerance = Math.Max(UniMath.Epsilon, Math.Min(road.Length, baseline.Length) * LengthTolerance);
            if (!(Math.Abs(baseline.Length - road.Length) <= tolerance))
                throw new ArgumentException(
                    $"The baseline is {baseline.Length} long and the road {road.Length}.", nameof(baseline));

            var cells = road.Rows.SelectMany(row => row.Cells).ToArray();
            _places = MergePlaces(cells, tolerance * 2f);
            if (cells.Any(cell => cell.Slant != null && _places[cell.From] == _places[cell.To]))
                throw new ArgumentException("A transition is too short for the length of the road.", nameof(road));

            _shaper = new RoadShaper(baseline);
            _shaper.EventHub.Connect(this).OnDisposing(Dispose);
            Axis = CreateSegment((0f, 0f), (road.Length, 0f), Cap.Linear);

            foreach (var border in road.Borders.Where(border => _places[border.From] < _places[border.To]))
                _ways.Add(CreateWay(border));
            foreach (var piece in cells.SelectMany(cell => new[] { cell.Left, cell.Right }).Distinct())
                if (HasPath(piece)) _paths.Add(piece, CreatePath(piece));
            foreach (var side in new[] { RoadSide.Start, RoadSide.End })
                foreach (var cell in road.GetEnd(side).Where(cell => cell.Left.Kind == PieceKind.Zone))
                    _zoneEnds.Add(CreateAcross(side, road.GetLine(cell.Row.Index), road.GetLine(cell.Row.Index + 1)));
        }

        // The rows are cut apart from each other, so two cuts can lie nearer than a segment can be long. They become
        // one at the place of the first one.
        private static Dictionary<float, float> MergePlaces(IEnumerable<Cell> cells, float gap)
        {
            var places = new Dictionary<float, float>();
            var last = 0f;

            foreach (var place in cells.SelectMany(cell => new[] { cell.From, cell.To }).OrderBy(each => each))
            {
                if (place - last > gap) last = place;
                places[place] = last;
            }

            return places;
        }

        // Segments --------------------
        private Way CreateWay(Border border)
        {
            var (start, end) = (FindLine(border.From), FindLine(border.To));
            var segment = CreateAlong(0f);
            // Empty pieces lie only at the outsides.
            var shoulder = border.Left == null ? -Road.Shoulder : border.Right == null ? Road.Shoulder : 0f;

            return new Way
            {
                Border = border,
                From = _places[border.From],
                IsDiagonal = start != end,
                Segment = segment,
                Edge = shoulder == 0f ? segment : CreateAlong(shoulder),
            };

            int FindLine(float distance) => Road.FindLine(border.GetOffset(distance));

            PolySegment CreateAlong(float beside) => CreateSegment(
                (_places[border.From], Road.GetLine(start) + beside),
                (_places[border.To], Road.GetLine(end) + beside),
                border.Cap);
        }

        // A lane that ends or starts in a triangle has no way through it.
        private bool HasPath(Piece piece) =>
            piece.Kind == PieceKind.Lane
            && (piece.Cells.Count > 1 || piece.Cells[0].Slant == null)
            && _places[piece.From] < _places[piece.To];

        private PolySegment CreatePath(Piece piece)
        {
            var (start, end) = (piece.Cells[0].Row.Index, piece.Cells[piece.Cells.Count - 1].Row.Index);
            // The left piece of a diagonal to the left is on its way from the row on the right.
            if (piece.Cells[0].Slant == Slant.Left) (start, end) = (end, start);

            return CreateSegment(
                (_places[piece.From], Road.GetMiddle(start)), (_places[piece.To], Road.GetMiddle(end)),
                piece.Cells[0].Cap);
        }

        private PolySegment CreateSegment(
            (float Distance, float Offset) from, (float Distance, float Offset) to, Cap cap)
        {
            var segment = new PolySegment(GetNode(from), GetNode(to), _shaper);
            segment.Values[ShaperValues.TargetSegmentLength] = from.Offset == to.Offset
                ? HingeGap
                : Math.Min(HingeGap, (to.Distance - from.Distance) / DiagonalParts);
            segment.Values[OffsetShaper.Smooth] = cap == Cap.Smooth ? 1f : 0f;
            (segment.Values[OffsetShaper.From], segment.Values[OffsetShaper.To]) = (from.Distance, to.Distance);
            (segment.Values[OffsetShaper.FromSide], segment.Values[OffsetShaper.ToSide]) = (from.Offset, to.Offset);
            _segments.Add(segment);

            return segment;
        }

        // The shaper puts them to their places.
        private Node GetNode((float Distance, float Offset) place)
        {
            if (!_nodes.TryGetValue(place, out var node)) _nodes.Add(place, node = new Node());
            return node;
        }

        // Queries --------------------
        /// <summary>
        /// The way along the middle of a lane, in the direction of the baseline whichever way the vehicles drive. It
        /// goes on into the one of the next piece. A piece that is no lane has none, and neither has one that only ends
        /// or starts in a triangle.
        /// </summary>
        public PolySegment GetPath(Piece piece)
        {
            if (piece == null) throw new ArgumentNullException(nameof(piece));
            return _paths.TryGetValue(piece, out var path) ? path : null;
        }

        /// <summary>
        /// The direction in which the road lies, seen from one of its ends, in degrees. It is the angle of a road in a
        /// Junction.
        /// </summary>
        public float GetAngle(RoadSide side)
        {
            var hinges = Axis.Hinges;
            if (hinges.Count < 2) throw new InvalidOperationException("The baseline is too short for the road.");

            return side == RoadSide.Start
                ? hinges[0].Rotation
                : UniMath.Rotation(hinges[hinges.Count - 1].Position, hinges[hinges.Count - 2].Position);
        }

        // The Node of the lines that reach an end of the road at an offset from its baseline.
        internal Node GetEndNode(RoadSide side, float offset) =>
            _nodes.TryGetValue((side == RoadSide.Start ? 0f : _places[Road.Length], offset), out var node)
                ? node
                : throw CreateEditedException();

        internal static Exception CreateEditedException() =>
            new InvalidOperationException("The road was edited after its lines were made.");

        // A straight way across an end of the road, with the road on its right. It belongs to the caller.
        internal LinearSegment CreateAcross(RoadSide side, float left, float right)
        {
            var (from, to) = (GetEndNode(side, left), GetEndNode(side, right));
            return side == RoadSide.End ? new LinearSegment(from, to) : new LinearSegment(to, from);
        }

        // Lifetime --------------------
        // Ends something together with the lines. Its meshes wait until all lines have followed the baseline.
        internal void Follow(IDisposable follower, Structure structure = null)
        {
            _followers.Add(follower);
            if (structure != null) _shaper.Structures.Add(structure);
        }

        internal void Unfollow(IDisposable follower, Structure structure = null)
        {
            _followers.Remove(follower);
            _shaper.Structures.Remove(structure);
        }

        /// <summary>
        /// Ends the lines with all meshes that were made of them. The baseline stays, and they also end together with
        /// it.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            foreach (var follower in Enumerable.Reverse(_followers).ToArray()) follower.Dispose();
            foreach (var segment in _zoneEnds) segment.Dispose();
            foreach (var segment in _segments) segment.Dispose();
            foreach (var node in _nodes.Values) node.Dispose();
            _shaper.Dispose();
        }
    }
}
