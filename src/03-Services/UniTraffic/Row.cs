using System.Collections.Generic;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// One row of the lane table: a place across the road between two lines that keep their distance from the
    /// baseline. Its cells follow one another from the start of the road to its end, and it is cut only where it
    /// changes.
    /// </summary>
    public class Row
    {
        // Front
        public Road Road { get; }
        /// <summary>
        /// Its place in the road, from the left.
        /// </summary>
        public int Index { get; internal set; }
        /// <summary>
        /// Along the road, without gaps.
        /// </summary>
        public IReadOnlyList<Cell> Cells => _cells;

        // Internal
        private readonly List<Cell> _cells = new();


        // Content
        internal Row(Road road) => Road = road;

        // Puts a cell in the order of the places where the cells start.
        internal void Add(Cell cell)
        {
            var index = _cells.FindIndex(other => other.From > cell.From);
            _cells.Insert(index < 0 ? _cells.Count : index, cell);
        }

        // The cell without a diagonal that holds a stretch clear of its ends, if there is one.
        internal Cell Find(float from, float to) =>
            _cells.Find(cell => cell.Slant == null && cell.From < from && to < cell.To);
    }
}
