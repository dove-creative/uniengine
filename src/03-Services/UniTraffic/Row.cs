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

        internal void Remove(Cell cell) => _cells.Remove(cell);

        // The cell without a diagonal that holds a stretch, if there is one. It has to go on at each side of the
        // stretch where the stretch has a transition.
        internal Cell Find(float from, float to, bool hasStart, bool hasEnd) => _cells.Find(cell =>
            cell.Slant == null
            && (hasStart ? cell.From < from : cell.From <= from)
            && (hasEnd ? to < cell.To : to <= cell.To));
    }
}
