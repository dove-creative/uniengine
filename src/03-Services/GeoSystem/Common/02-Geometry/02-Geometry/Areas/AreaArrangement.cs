using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    // The outlines of several areas, divided wherever they meet, so that two edges only have ends in common. From
    // these it finds the edges with some area on one side and none on the other.
    internal class AreaArrangement
    {
        // Internal --------------------
        private readonly GridBox _box;
        private readonly int _count;
        private List<Edge> _edges;

        // From its smaller to its larger point.
        private class Edge
        {
            public GridPoint From;
            public GridPoint To;
            // How often each area goes along it, less how often it comes back.
            public int[] Counts;
            public List<GridPoint> Cuts;
            public long Low => Math.Min(From.Y, To.Y);
            public long High => Math.Max(From.Y, To.Y);
        }


        // Content --------------------
        // Construction
        // Each way is closed and goes counterclockwise around its area, inside of a box.
        public AreaArrangement(IReadOnlyList<IReadOnlyList<GridPoint>> ways, GridBox box)
        {
            (_box, _count) = (box, ways.Count);
            var edges = new Dictionary<(GridPoint, GridPoint), Edge>();

            for (int area = 0; area < ways.Count; area++)
            {
                var way = ways[area];
                for (int i = 0; i < way.Count; i++)
                    if (Find(edges, way[i], way[(i + 1) % way.Count], out var sign) is { } edge)
                        edge.Counts[area] += sign;
            }

            _edges = Sort(edges);
            // A division moves the edges a little, which can make them meet again. But all that are divided get
            // shorter, so it ends, and mostly the second round finds nothing.
            while (Divide()) { }
        }

        // The edge between two points, and 1 when it goes the same way or -1. Null when both are the same point.
        private Edge Find(
            Dictionary<(GridPoint, GridPoint), Edge> edges, GridPoint from, GridPoint to, out int sign)
        {
            sign = Math.Sign(to.CompareTo(from));
            if (sign == 0) return null;
            if (sign < 0) (from, to) = (to, from);
            if (!edges.TryGetValue((from, to), out var edge))
                edges.Add((from, to), edge = new Edge { From = from, To = to, Counts = new int[_count] });
            return edge;
        }

        // Where an area comes back along its own way there is nothing.
        private static List<Edge> Sort(Dictionary<(GridPoint, GridPoint), Edge> edges)
        {
            var sorted = new List<Edge>(edges.Count);
            foreach (var edge in edges.Values)
                if (Array.Exists(edge.Counts, count => count != 0)) sorted.Add(edge);
            // No two of them have both points in common.
            sorted.Sort((one, other) =>
                one.From.CompareTo(other.From) is not 0 and var order ? order : one.To.CompareTo(other.To));

            return sorted;
        }

        // Division --------------------
        private bool Divide()
        {
            var areMeeting = false;

            for (int i = 0; i < _edges.Count; i++)
            {
                var one = _edges[i];
                var (low, high) = (one.Low, one.High);

                for (int j = i + 1; j < _edges.Count && _edges[j].From.X <= one.To.X; j++)
                    if (_edges[j].Low <= high && _edges[j].High >= low) areMeeting |= Meet(one, _edges[j]);
            }

            if (!areMeeting) return false;
            var isDivided = false;
            var edges = new Dictionary<(GridPoint, GridPoint), Edge>(_edges.Count);

            foreach (var edge in _edges)
            {
                var cuts = ChooseCuts(edge);
                isDivided |= cuts.Count > 0;
                // Most of them stay as they are.
                edge.Cuts = null;
                if (cuts.Count == 0 && edges.TryAdd((edge.From, edge.To), edge)) continue;

                var from = edge.From;
                for (int i = 0; i <= cuts.Count; i++)
                {
                    var to = i < cuts.Count ? cuts[i] : edge.To;
                    // Points that have been rounded can lie the other way around.
                    if (Find(edges, from, to, out var sign) is { } part)
                        for (int area = 0; area < _count; area++) part.Counts[area] += sign * edge.Counts[area];
                    from = to;
                }
            }

            _edges = Sort(edges);
            return isDivided;
        }

        // In the order of the edge, and only those that leave nothing as long as the edge itself. Otherwise the two
        // diagonals of a rectangle that is one step wide would become each other without an end. What is left out is
        // found again in the next round.
        private static IReadOnlyList<GridPoint> ChooseCuts(Edge edge)
        {
            if (edge.Cuts == null) return Array.Empty<GridPoint>();
            var chosen = new List<GridPoint>();
            var (last, length) = (edge.From, GridPoint.GetDistanceSquared(edge.From, edge.To));

            foreach (var cut in edge.Cuts.OrderBy(cut => GetWay(edge, cut)))
            {
                if (GridPoint.GetDistanceSquared(last, cut) >= length
                    || GridPoint.GetDistanceSquared(cut, edge.To) >= length) continue;
                chosen.Add(cut);
                last = cut;
            }

            return chosen;
        }

        private static double GetWay(Edge edge, GridPoint point) =>
            (double)(edge.To.X - edge.From.X) * (point.X - edge.From.X)
            + (double)(edge.To.Y - edge.From.Y) * (point.Y - edge.From.Y);

        // Finds where one of two edges ends on the other, or where they cross.
        private bool Meet(Edge one, Edge other)
        {
            var (a, b, c, d) = (one.From, one.To, other.From, other.To);
            if (CutAt(one, c) | CutAt(one, d) | CutAt(other, a) | CutAt(other, b)) return true;

            var (toA, toB) = (GridPoint.Cross(c, d, a), GridPoint.Cross(c, d, b));
            var (toC, toD) = (GridPoint.Cross(a, b, c), GridPoint.Cross(a, b, d));
            if (toA == 0 || toB == 0 || toC == 0 || toD == 0 || toA > 0 == toB > 0 || toC > 0 == toD > 0) return false;
            var point = _box.GetInside(GetMeeting(one, toA, toB));
            Cut(one, point);
            Cut(other, point);

            return true;
        }

        // An edge that passes a point nearer than one step of the grid goes through it. Otherwise lines that nearly
        // are the same would cross each other again and again. But what lies on the border stays as it is there.
        private bool CutAt(Edge edge, GridPoint point)
        {
            var (x, y) = ((double)edge.To.X - edge.From.X, (double)edge.To.Y - edge.From.Y);
            var way = x * (point.X - edge.From.X) + y * (point.Y - edge.From.Y);
            var lengthSquared = x * x + y * y;
            if (way <= 0d || way >= lengthSquared) return false;
            var side = (double)GridPoint.Cross(edge.From, edge.To, point);
            if (side * side > lengthSquared) return false;
            var (sides, pointSides) = (_box.GetSides(edge.From) & _box.GetSides(edge.To), _box.GetSides(point));
            if ((sides | pointSides) != 0 && (sides & pointSides) == 0) return false;

            Cut(edge, point);
            return true;
        }

        private static void Cut(Edge edge, GridPoint point) => (edge.Cuts ??= new()).Add(point);

        // On the way of an edge, whose ends lie on both sides of the other one.
        private static GridPoint GetMeeting(Edge edge, double fromSide, double toSide)
        {
            var rate = fromSide / (fromSide - toSide);
            return new GridPoint(
                edge.From.X + (long)Math.Round((edge.To.X - edge.From.X) * rate),
                edge.From.Y + (long)Math.Round((edge.To.Y - edge.From.Y) * rate));
        }

        // Border --------------------
        // Every edge with some area on its left and none on its right.
        public List<(GridPoint From, GridPoint To)> FindBorder()
        {
            var border = new List<(GridPoint From, GridPoint To)>();
            var counts = new int[_count];

            foreach (var edge in _edges)
            {
                // How often each area goes around a place right beside the middle of the edge, by all that lies in one
                // direction from there: on the right of a steep edge, and above a flat one.
                var isSteep = edge.High - edge.Low >= edge.To.X - edge.From.X;
                Array.Clear(counts, 0, _count);
                foreach (var other in _edges)
                {
                    var sign = other == edge ? 0 : Pass(edge, other, isSteep);
                    if (sign == 0) continue;
                    for (int area = 0; area < _count; area++) counts[area] += sign * other.Counts[area];
                }

                // On the other side the edge itself also counts.
                var isLeft = !isSteep || edge.To.Y < edge.From.Y;
                var (isThere, isBehind) = (false, false);
                for (int area = 0; area < _count; area++)
                {
                    isThere |= counts[area] > 0;
                    isBehind |= counts[area] + (isLeft ? -edge.Counts[area] : edge.Counts[area]) > 0;
                }

                if (isThere == isBehind) continue;
                border.Add(isThere == isLeft ? (edge.From, edge.To) : (edge.To, edge.From));
            }

            return border;
        }

        // 1 when the other edge goes counterclockwise past the middle of an edge in the direction that counts, and -1
        // when it goes clockwise. Otherwise it is 0.
        private static int Pass(Edge edge, Edge other, bool isSteep)
        {
            var (from, to) = (other.From, other.To);
            // Twice as large, so that the middle also lies on the grid.
            var (x, y) = (edge.From.X + edge.To.X, edge.From.Y + edge.To.Y);
            if (isSteep ? from.Y * 2 > y == to.Y * 2 > y : from.X * 2 > x == to.X * 2 > x) return 0;

            var side = (to.X - from.X) * (y - from.Y * 2) - (to.Y - from.Y) * (x - from.X * 2);
            // Every edge goes to the right, so one above the middle has it on its right.
            if (!isSteep) return side < 0 ? -1 : 0;
            if (to.Y > from.Y) return side > 0 ? 1 : 0;
            return side < 0 ? -1 : 0;
        }
    }
}
