using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    // A rectangle of the grid that ways around some ground are cut to. What the ways have on its border is the same for
    // the next rectangle on the other side.
    internal class GridBox
    {
        // Front
        public GridPoint Low { get; }
        public GridPoint High { get; }

        // The sides that a point lies on.
        [Flags]
        public enum Sides
        {
            None = 0,
            Left = 1 << 0,
            Right = 1 << 1,
            Bottom = 1 << 2,
            Top = 1 << 3,
        }


        // Content --------------------
        public GridBox(GridPoint low, GridPoint high) => (Low, High) = (low, high);

        public Sides GetSides(GridPoint point) =>
            (point.X == Low.X ? Sides.Left : point.X == High.X ? Sides.Right : Sides.None)
            | (point.Y == Low.Y ? Sides.Bottom : point.Y == High.Y ? Sides.Top : Sides.None);

        // The nearest point that does not lie on the border.
        public GridPoint GetInside(GridPoint point) => new(
            Math.Clamp(point.X, Low.X + 1, High.X - 1), Math.Clamp(point.Y, Low.Y + 1, High.Y - 1));

        // Ways --------------------
        // Closed ways, without those that do not come inside.
        public GridPoint[][] Cut(IEnumerable<GridPoint[]> ways) =>
            ways.Select(Clip).Where(way => way.Length > 2).ToArray();

        // What lies outside is pushed onto the border, so everything inside is still surrounded as often as before.
        private GridPoint[] Clip(GridPoint[] way)
        {
            var clipped = new List<GridPoint>();

            for (int i = 0; i < way.Length; i++)
                foreach (var point in FindCuts(way[i], way[(i + 1) % way.Length]).Prepend(way[i]))
                {
                    var pushed = new GridPoint(
                        Math.Clamp(point.X, Low.X, High.X), Math.Clamp(point.Y, Low.Y, High.Y));
                    if (clipped.Count == 0 || clipped[clipped.Count - 1] != pushed) clipped.Add(pushed);
                }

            // Along a side only the first and the last point count. A long way outside would have many others.
            for (int i = 0; i < clipped.Count && clipped.Count > 2;)
            {
                var (before, after) = (
                    clipped[(i + clipped.Count - 1) % clipped.Count], clipped[(i + 1) % clipped.Count]);
                if ((GetSides(before) & GetSides(clipped[i]) & GetSides(after)) == 0)
                {
                    i++;
                    continue;
                }

                clipped.RemoveAt(i);
                i = Math.Max(0, i - 1);
            }

            return clipped.ToArray();
        }

        // Where an edge crosses the lines of the four sides. Each place only depends on the edge and one line, so the
        // next rectangle finds the same one, and so does another area on the other side of the edge.
        private IEnumerable<GridPoint> FindCuts(GridPoint from, GridPoint to)
        {
            var isForward = from.CompareTo(to) < 0;
            var (start, end) = isForward ? (from, to) : (to, from);
            var cuts = new List<(double Rate, GridPoint Point)>();

            foreach (var x in new[] { Low.X, High.X })
                if (TryGetRate(start.X, end.X, x, out var rate))
                    cuts.Add((rate, new GridPoint(x, start.Y + (long)Math.Round((end.Y - start.Y) * rate))));
            foreach (var y in new[] { Low.Y, High.Y })
                if (TryGetRate(start.Y, end.Y, y, out var rate))
                    cuts.Add((rate, new GridPoint(start.X + (long)Math.Round((end.X - start.X) * rate), y)));

            return cuts.OrderBy(cut => isForward ? cut.Rate : -cut.Rate).Select(cut => cut.Point);

            static bool TryGetRate(long start, long end, long line, out double rate)
            {
                rate = start == end ? 0d : (double)(line - start) / (end - start);
                return start < line && line < end || end < line && line < start;
            }
        }
    }
}
