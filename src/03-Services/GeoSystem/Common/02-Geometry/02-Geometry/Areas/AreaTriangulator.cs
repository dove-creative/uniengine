using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    // Divides everything on the left of some edges into triangles, which go counterclockwise. The edges only have ends
    // in common, and lie around each hole as well.
    internal class AreaTriangulator
    {
        // Front --------------------
        public List<GridPoint> Points { get; } = new();
        // The corners as numbers of the Points.
        public List<(int A, int B, int C)> Triangles { get; } = new();

        // Internal
        private readonly Dictionary<GridPoint, int> _numbers = new();

        // One of a ring. Several corners can lie at the same point.
        private class Corner
        {
            // Front
            public GridPoint Point { get; }
            public Corner Before { get; private set; }
            public Corner After { get; private set; }
            // Everything in the ring, beginning with this one.
            public IEnumerable<Corner> Ring
            {
                get
                {
                    yield return this;
                    for (var corner = After; corner != this; corner = corner.After) yield return corner;
                }
            }


            // Content
            public Corner(GridPoint point) => Point = point;

            public static Corner CreateRing(IEnumerable<GridPoint> points)
            {
                var corners = points.Select(point => new Corner(point)).ToArray();
                for (int i = 0; i < corners.Length; i++) corners[i].GoTo(corners[(i + 1) % corners.Length]);
                return corners[0];
            }

            public void GoTo(Corner corner) => (After, corner.Before) = (corner, this);

            // Whether the way to a point starts on the left of the ring.
            public bool LooksInsideTo(GridPoint point)
            {
                var isLeftOfFirst = GridPoint.Cross(Before.Point, Point, point) > 0;
                var isLeftOfSecond = GridPoint.Cross(Point, After.Point, point) > 0;
                return GridPoint.Cross(Before.Point, Point, After.Point) >= 0
                    ? isLeftOfFirst && isLeftOfSecond : isLeftOfFirst || isLeftOfSecond;
            }
        }


        // Content --------------------
        public AreaTriangulator(IReadOnlyList<(GridPoint From, GridPoint To)> edges)
        {
            var rings = FindRings(edges).Select(ring => (Points: ring, Area: GetArea(ring))).ToArray();
            var holes = rings.Where(ring => ring.Area < 0d).Select(ring => ring.Points).ToList();

            // A hole belongs to the smallest ring around it.
            foreach (var (points, _) in rings.Where(ring => ring.Area > 0d).OrderBy(ring => ring.Area))
            {
                var own = holes.Where(hole => IsAround(points, hole)).ToArray();
                holes.RemoveAll(own.Contains);
                Cut(Join(points, own));
            }
        }

        // Rings --------------------
        // Counterclockwise around the ground, and clockwise around its holes.
        private static IEnumerable<GridPoint[]> FindRings(IReadOnlyList<(GridPoint From, GridPoint To)> edges)
        {
            // The first edge from each point, and after each edge the next one from the same point, or -1.
            var first = new Dictionary<GridPoint, int>(edges.Count);
            var next = new int[edges.Count];
            for (int i = edges.Count - 1; i >= 0; i--)
            {
                next[i] = first.TryGetValue(edges[i].From, out var other) ? other : -1;
                first[edges[i].From] = i;
            }

            var isGone = new bool[edges.Count];
            var ring = new List<GridPoint>();
            for (int start = 0; start < edges.Count; start++)
            {
                if (isGone[start]) continue;
                ring.Clear();
                for (int edge = start; edge >= 0; edge = FindNext(edge))
                {
                    isGone[edge] = true;
                    ring.Add(edges[edge].From);
                    if (edges[edge].To == edges[start].From) break;
                }

                // Without what lies on the straight way between two others.
                var bends = new List<GridPoint>(ring.Count);
                for (int i = 0; i < ring.Count; i++)
                    if (GridPoint.Cross(
                        ring[(i + ring.Count - 1) % ring.Count], ring[i], ring[(i + 1) % ring.Count]) != 0)
                        bends.Add(ring[i]);
                if (bends.Count > 2) yield return bends.ToArray();
            }

            // With several ways on, the first one clockwise from the way back has the same ground on its left.
            int FindNext(int edge)
            {
                var ((last, place), way) = (edges[edge], -1);
                for (int other = first[place]; other >= 0; other = next[other])
                    if (!isGone[other]
                        && (way < 0 || ComesBefore(place, last, edges[other].To, edges[way].To))) way = other;
                return way;
            }
        }

        // Clockwise around a point, from the way back.
        private static bool ComesBefore(GridPoint place, GridPoint back, GridPoint one, GridPoint other)
        {
            var isRight = GridPoint.Cross(place, back, one) < 0;
            if (isRight != GridPoint.Cross(place, back, other) < 0) return isRight;
            return GridPoint.Cross(place, one, other) < 0;
        }

        private static double GetArea(GridPoint[] ring)
        {
            var area = 0d;
            for (int i = 2; i < ring.Length; i++) area += GridPoint.Cross(ring[0], ring[i - 1], ring[i]);
            return area;
        }

        private static bool IsAround(GridPoint[] ring, GridPoint[] hole)
        {
            foreach (var point in hole)
            {
                // Both can touch at a corner, which says nothing.
                if (ring.Contains(point)) continue;
                var isInside = false;

                for (int i = 0; i < ring.Length; i++)
                {
                    var (from, to) = (ring[i], ring[(i + 1) % ring.Length]);
                    if (from.Y > point.Y == to.Y > point.Y) continue;
                    if (GridPoint.Cross(from, to, point) > 0 == to.Y > from.Y) isInside = !isInside;
                }

                return isInside;
            }

            return false;
        }

        // Holes --------------------
        // One ring around the ground and all of its holes, with a bridge to each of them.
        private static Corner Join(GridPoint[] points, IEnumerable<GridPoint[]> holes)
        {
            var ring = Corner.CreateRing(points);
            // No other hole lies between the ring and the rightmost corner of all.
            var rest = holes.Select(hole => hole.Aggregate((one, other) => one.CompareTo(other) > 0 ? one : other))
                .Zip(holes, (last, hole) => Corner.CreateRing(hole).Ring.First(corner => corner.Point == last))
                .OrderByDescending(corner => corner.Point).ToList();

            while (rest.Count > 0)
            {
                var hole = rest[0];
                rest.RemoveAt(0);
                var all = rest.Append(hole).Append(ring).SelectMany(corner => corner.Ring).ToArray();
                var end = ring.Ring.OrderBy(corner => GridPoint.GetDistanceSquared(corner.Point, hole.Point))
                    .FirstOrDefault(corner => CanSee(hole, corner, all));
                if (end == null) continue;

                var (holeAgain, endAgain) = (new Corner(hole.Point), new Corner(end.Point));
                hole.Before.GoTo(holeAgain);
                endAgain.GoTo(end.After);
                holeAgain.GoTo(endAgain);
                end.GoTo(hole);
            }

            return ring;
        }

        // Whether nothing lies between two corners.
        private static bool CanSee(Corner one, Corner other, Corner[] corners)
        {
            var (from, to) = (one.Point, other.Point);
            if (from == to || !one.LooksInsideTo(to) || !other.LooksInsideTo(from)) return false;

            foreach (var corner in corners)
            {
                var (a, b) = (corner.Point, corner.After.Point);
                var (toA, toB) = (GridPoint.Cross(from, to, a), GridPoint.Cross(from, to, b));
                if (toA == 0 && a != from && a != to && IsBetween(from, to, a)) return false;
                if (toA == 0 || toB == 0 || toA > 0 == toB > 0) continue;
                var (toFrom, toTo) = (GridPoint.Cross(a, b, from), GridPoint.Cross(a, b, to));
                if (toFrom != 0 && toTo != 0 && toFrom > 0 != toTo > 0) return false;
            }

            return true;
        }

        // For a point on the line through both.
        private static bool IsBetween(GridPoint from, GridPoint to, GridPoint point) =>
            from.CompareTo(point) < 0 == point.CompareTo(to) < 0;

        // Triangles --------------------
        // Cuts off one corner after another, until nothing is left.
        private void Cut(Corner corner)
        {
            var count = corner.Ring.Count();

            // Every ring has a corner that can be cut off.
            for (int misses = 0; count > 2 && misses < count;)
            {
                var (before, after) = (corner.Before, corner.After);
                // What is left of a bridge once one side of it is gone.
                var isEmpty = before.Point == after.Point || corner.Point == after.Point;

                if (!isEmpty && !CanCut(corner))
                {
                    corner = after;
                    misses++;
                    continue;
                }

                if (!isEmpty) Triangles.Add((GetNumber(before), GetNumber(corner), GetNumber(after)));
                before.GoTo(after);
                (count, misses) = (count - 1, 0);
                // Right beside it the next triangle would be thin.
                corner = isEmpty ? before : after.After;
            }
        }

        // Whether nothing else of the ring lies in the triangle of a corner.
        private static bool CanCut(Corner corner)
        {
            var (a, b, c) = (corner.Before.Point, corner.Point, corner.After.Point);
            if (GridPoint.Cross(a, b, c) <= 0) return false;

            for (var other = corner.After.After; other != corner.Before; other = other.After)
            {
                // What starts at the same point goes another way, as the ground is not there twice.
                var point = other.Point;
                if (point == a || point == b || point == c) continue;
                if (GridPoint.Cross(a, b, point) >= 0 && GridPoint.Cross(b, c, point) >= 0
                    && GridPoint.Cross(c, a, point) >= 0) return false;
            }

            return true;
        }

        private int GetNumber(Corner corner)
        {
            if (_numbers.TryGetValue(corner.Point, out var number)) return number;
            Points.Add(corner.Point);
            return _numbers[corner.Point] = Points.Count - 1;
        }
    }
}
