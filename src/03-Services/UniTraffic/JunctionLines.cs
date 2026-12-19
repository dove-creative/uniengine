using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mathematics;
using ISegment = BlackThunder.GeoSystem.Geometry.Planar.ISegment;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A junction on the ground. Lanes and borders go on from the end of one road into the end of another along smooth
    /// curves, which share the Nodes of the roads and follow their baselines. The table is read once, and an edited one
    /// needs other JunctionLines. So does a road that has passed its neighbor.
    /// </summary>
    public class JunctionLines : IDisposable
    {
        // Front
        public Junction Junction { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal --------------------
        // All lines go around the junction counterclockwise.
        internal IReadOnlyList<Corner> Corners { get; private set; }
        // The ends of the roads and the edges of the corners, which go on into each other.
        internal IReadOnlyList<ISegment> Edges { get; private set; }
        // Across the lanes that come in, with the road on the right.
        internal IReadOnlyList<LinearSegment> Stops { get; private set; }
        internal IReadOnlyList<PolySegment> Guides { get; private set; }
        // What goes on along the road through the junction.
        internal IReadOnlyList<PolySegment> Dashed { get; private set; }
        internal IReadOnlyList<PolySegment> Yellow { get; private set; }

        // Between two neighboring roads, from the left side of one to the right side of the next.
        internal class Corner
        {
            public PolySegment Outline;
            // Where the pavement ends.
            public PolySegment Edge;
            public JoinShaper Shaper;
        }

        // The end of a road, seen from the middle of the junction.
        private class End
        {
            public Arm Arm;
            public RoadLines Lines;
            public (Node Left, Node Right) Outline;
            public (Node Left, Node Right) Edge;
            public Vector2 Middle => (Outline.Left.Position + Outline.Right.Position) / 2f;
            public ConnectionSide Side => Arm.Side == RoadSide.Start ? ConnectionSide.From : ConnectionSide.To;
        }

        // How many times as far as the ends of the roads.
        private const float FarAway = 10f;
        private readonly RoadLines[] _roads;
        private readonly Dictionary<(End From, End To), JoinShaper> _shapers = new();
        private readonly List<ISegment> _segments = new();
        private readonly Dictionary<LaneLink, PolySegment> _paths = new();
        // What was made of the lines, which ends before them.
        private readonly List<IDisposable> _followers = new();


        // Content --------------------
        // Construction
        /// <summary>
        /// Takes the lines of each road that lies at the junction, in any order. At least two ends have to lie there.
        /// </summary>
        public JunctionLines(Junction junction, params RoadLines[] roads)
        {
            Junction = junction ?? throw new ArgumentNullException(nameof(junction));
            _roads = roads?.ToArray() ?? throw new ArgumentNullException(nameof(roads));
            if (_roads.Any(lines => lines == null || lines.IsDisposed))
                throw new ArgumentException("The lines must exist.", nameof(roads));
            if (_roads.Length != _roads.Select(lines => lines.Road).Distinct().Count()
                || !junction.Arms.Select(arm => arm.Road).ToHashSet().SetEquals(_roads.Select(lines => lines.Road)))
                throw new ArgumentException("Each road of the junction needs its lines.", nameof(roads));
            if (junction.Arms.Count < 2)
                throw new ArgumentException("A junction has at least two ends of roads.", nameof(junction));

            try
            {
                var ends = SortEnds(junction.Arms.Select(CreateEnd).ToArray());
                Corners = ends.Select((end, i) => CreateCorner(end, ends[(i + 1) % ends.Length])).ToArray();
                Edges = ends.SelectMany((end, i) => new ISegment[] { CreateEdge(end), Corners[i].Edge }).ToArray();
                foreach (var link in junction.Links) _paths.Add(link, CreatePath(link, ends));

                Stops = ends.Length > 2 ? ends.Where(end => !GoesThrough(end)).SelectMany(CreateStops).ToArray()
                    : Array.Empty<LinearSegment>();
                Guides = junction.Guides.Select(guide => (Find(ends, guide.From), Find(ends, guide.To)))
                    .Where(pair => pair.Item1.Arm.Inbound.Count > 0 && pair.Item2.Arm.Outbound.Count > 0)
                    .Select(pair => CreateGuide(pair.Item1, pair.Item2)).ToArray();
                (Dashed, Yellow) = CreateThrough(ends);
            }
            catch
            {
                Dispose();
                throw;
            }

            foreach (var lines in _roads) lines.Follow(this);
        }

        // Ends --------------------
        private End CreateEnd(Arm arm)
        {
            var (road, lines) = (arm.Road, Array.Find(_roads, lines => lines.Road == arm.Road));
            var rows = road.GetEnd(arm.Side).Where(cell => cell.Left.Kind != PieceKind.Empty)
                .Select(cell => cell.Row.Index).ToArray();
            if (rows.Length == 0) throw new InvalidOperationException("A road has nothing left at the junction.");
            var (left, right) = (road.GetLine(rows[0]), road.GetLine(rows[rows.Length - 1] + 1));

            return new End
            {
                Arm = arm,
                Lines = lines,
                Outline = Turn(left, right),
                Edge = Turn(left - road.Shoulder, right + road.Shoulder),
            };

            // The left side of a road that ends here is on the right, seen from the junction.
            (Node Left, Node Right) Turn(float left, float right)
            {
                var (one, other) = (lines.GetEndNode(arm.Side, left), lines.GetEndNode(arm.Side, right));
                return arm.Side == RoadSide.Start ? (one, other) : (other, one);
            }
        }

        // By the places where the roads come from, far away. A road can reach further in than its neighbors, so the
        // ends themselves do not always lie around the middle.
        private End[] SortEnds(End[] ends)
        {
            var middle = ends.Aggregate(Vector2.Zero, (sum, end) => sum + end.Middle) / ends.Length;
            var reach = ends.Max(end => Vector2.Distance(middle, end.Middle)) * FarAway;

            return ends.OrderBy(end =>
            {
                var angle = end.Lines.GetAngle(end.Arm.Side) * MathF.PI / 180f;
                return UniMath.Rotation(
                    middle, end.Middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach);
            }).ToArray();
        }

        private static End Find(End[] ends, Arm arm) => Array.Find(ends, end => end.Arm == arm);

        private bool GoesThrough(End end) =>
            Junction.Through is { } arms && (end.Arm == arms.From || end.Arm == arms.To);

        // Curves --------------------
        private Corner CreateCorner(End end, End next)
        {
            var outline = CreateCurve(end, end.Outline.Left, next, next.Outline.Right);
            var hasShoulder = end.Edge != end.Outline || next.Edge != next.Outline;

            return new Corner
            {
                Outline = outline,
                Edge = hasShoulder ? CreateCurve(end, end.Edge.Left, next, next.Edge.Right) : outline,
                Shaper = GetShaper(end, next),
            };
        }

        private PolySegment CreatePath(LaneLink link, End[] ends)
        {
            var (from, to) = (Find(ends, link.FromArm), Find(ends, link.ToArm));
            return CreateCurve(from, GetNode(from, link.From), to, GetNode(to, link.To));

            Node GetNode(End end, Piece lane)
            {
                var path = end.Lines.GetPath(lane) ?? throw RoadLines.CreateEditedException();
                return (Node)(end.Arm.Side == RoadSide.Start ? path.From : path.To);
            }
        }

        // The lanes on the far left for a driver, on both roads.
        private PolySegment CreateGuide(End from, End to)
        {
            var (inbound, outbound) = (from.Arm.Inbound, to.Arm.Outbound);
            return CreateCurve(
                from, GetLeftNode(from, inbound[inbound.Count - 1]), to, GetLeftNode(to, outbound[outbound.Count - 1]));
        }

        // Every line between two lanes goes on into the line of the same kind at the same place, counted from the right
        // side in each direction.
        private (PolySegment[] Dashed, PolySegment[] Yellow) CreateThrough(End[] ends)
        {
            var (dashed, yellow) = (new List<PolySegment>(), new List<PolySegment>());
            if (Junction.Through is not { } arms) return (dashed.ToArray(), yellow.ToArray());
            var (one, other) = (Find(ends, arms.From), Find(ends, arms.To));

            foreach (var (from, to) in new[] { (one, other), (other, one) })
                foreach (var (lane, next) in from.Arm.Inbound.Zip(to.Arm.Outbound, (lane, next) => (lane, next)))
                {
                    var kind = GetLeftKind(from, lane);
                    if (kind == null || kind != GetLeftKind(to, next)) continue;
                    // The center line is on the left in both directions.
                    if (kind == LineKind.Center && from == other && yellow.Any(line =>
                        line.From == GetLeftNode(to, next) && line.To == GetLeftNode(from, lane))) continue;

                    (kind == LineKind.Dashed ? dashed : yellow).Add(
                        CreateCurve(from, GetLeftNode(from, lane), to, GetLeftNode(to, next)));
                }

            return (dashed.ToArray(), yellow.ToArray());
        }

        // The line on the left of a lane for its driver, at the end of the road.
        private Node GetLeftNode(End end, Piece lane)
        {
            var row = lane.Cells[0].Row.Index;
            return end.Lines.GetEndNode(
                end.Arm.Side, end.Arm.Road.GetLine(lane.Direction == LaneDirection.Forward ? row : row + 1));
        }

        // Nothing for an outer line, which is there anyway.
        private LineKind? GetLeftKind(End end, Piece lane)
        {
            var beside = lane.Cells[0].Row.Index + (lane.Direction == LaneDirection.Forward ? -1 : 1);
            var neighbor = end.Arm.Road.GetEnd(end.Arm.Side).ElementAtOrDefault(beside)?.Left;
            return neighbor == null || neighbor.Kind == PieceKind.Empty ? null : Border.GetKind(lane, neighbor);
        }

        private PolySegment CreateCurve(End from, Node start, End to, Node end)
        {
            var curve = new PolySegment(start, end, GetShaper(from, to));
            curve.Values[ShaperValues.TargetSegmentLength] = RoadLines.HingeGap;
            _segments.Add(curve);

            return curve;
        }

        private JoinShaper GetShaper(End from, End to)
        {
            if (!_shapers.TryGetValue((from, to), out var shaper))
                _shapers.Add((from, to), shaper = new JoinShaper(from.Lines.Axis, from.Side, to.Lines.Axis, to.Side));
            return shaper;
        }

        // Across the roads --------------------
        private LinearSegment CreateEdge(End end)
        {
            var edge = new LinearSegment(end.Edge.Right, end.Edge.Left);
            _segments.Add(edge);

            return edge;
        }

        // One for all lanes that lie side by side.
        private IEnumerable<LinearSegment> CreateStops(End end)
        {
            var (road, side) = (end.Arm.Road, end.Arm.Side);
            var rows = end.Arm.Inbound.Select(lane => lane.Cells[0].Row.Index).OrderBy(row => row);
            // Rows that follow each other are equally far from their places in the list.
            var runs = rows.Select((row, i) => (Row: row, Start: row - i))
                .GroupBy(each => each.Start, each => each.Row);

            foreach (var run in runs)
            {
                var stop = end.Lines.CreateAcross(side, road.GetLine(run.First()), road.GetLine(run.Last() + 1));
                _segments.Add(stop);
                yield return stop;
            }
        }

        // Queries
        /// <summary>
        /// The way of the vehicles along a link, from the path of the lane that comes in to the one of the lane that
        /// leaves. A link that was made after the lines has none.
        /// </summary>
        public PolySegment GetPath(LaneLink link)
        {
            if (link == null) throw new ArgumentNullException(nameof(link));
            return _paths.TryGetValue(link, out var path) ? path : null;
        }

        // Lifetime --------------------
        // Ends something together with the lines. Its meshes wait until all lines have followed a baseline.
        internal void Follow(IDisposable follower, Structure structure)
        {
            _followers.Add(follower);
            foreach (var lines in _roads) lines.Follow(follower, structure);
        }

        internal void Unfollow(IDisposable follower, Structure structure)
        {
            _followers.Remove(follower);
            foreach (var lines in _roads) lines.Unfollow(follower, structure);
        }

        /// <summary>
        /// Ends the lines with all meshes that were made of them. The roads stay. It also ends together with the lines
        /// of any road.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            foreach (var lines in _roads) lines.Unfollow(this);
            foreach (var follower in Enumerable.Reverse(_followers).ToArray()) follower.Dispose();
            foreach (var segment in _segments) segment.Dispose();
            foreach (var shaper in _shapers.Values) shaper.Dispose();
        }
    }
}
