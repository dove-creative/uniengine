using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Where roads meet. The lanes at the end of a road go on into the lanes at the start of others, by the same next
    /// pieces as inside a road.
    /// </summary>
    public class Junction
    {
        // Front
        /// <summary>
        /// The pieces at the ends of roads that go on into other roads here. They are found again on each call, so
        /// that edits to the roads show.
        /// </summary>
        public IReadOnlyList<Piece> Ends => _roads
            .SelectMany(road => road.Rows)
            .Select(row => row.Cells[row.Cells.Count - 1].Right)
            .Where(piece => piece.Next != null)
            .ToList();

        // Internal
        private readonly List<Road> _roads = new();


        // Content
        /// <summary>
        /// Makes a lane at the end of a road go on into a lane at the start of a road, the same way.
        /// </summary>
        public void Connect(Piece end, Piece start)
        {
            if (end == null) throw new ArgumentNullException(nameof(end));
            if (start == null) throw new ArgumentNullException(nameof(start));

            if (!Lies(end, row => row.Cells[row.Cells.Count - 1]))
                throw new ArgumentException("The piece lies at the end of a road.", nameof(end));
            if (!Lies(start, row => row.Cells[0]))
                throw new ArgumentException("The piece lies at the start of a road.", nameof(start));
            if (end.Kind != PieceKind.Lane || start.Kind != PieceKind.Lane || end.Direction != start.Direction)
                throw new ArgumentException("A lane goes on only into a lane that goes the same way.", nameof(start));
            if (end.Next != null || start.Previous != null)
                throw new InvalidOperationException("The lane goes on already.");

            Piece.Link(end, start);
            var road = end.Cells[0].Row.Road;
            if (!_roads.Contains(road)) _roads.Add(road);
        }

        // Whether a piece fills the cell of its row that is given.
        private static bool Lies(Piece piece, Func<Row, Cell> find) =>
            piece.Cells.Count == 1 && find(piece.Cells[0].Row) == piece.Cells[0];
    }
}
