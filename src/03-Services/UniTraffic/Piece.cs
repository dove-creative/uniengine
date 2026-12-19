using System.Collections.Generic;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// What lies in a cell, or on one side of its diagonal: a stretch of a lane, of a zone, or nothing. A piece that
    /// moves over to the next row lies in a triangle of both.
    /// </summary>
    public class Piece
    {
        // Front
        public PieceKind Kind { get; }
        /// <summary>
        /// The way that vehicles drive along a lane. A zone keeps the one of the lane that it was made for.
        /// </summary>
        public LaneDirection Direction { get; }
        /// <summary>
        /// The cell that it lies in, or the two side by side where it moves over to the next row, from the left.
        /// </summary>
        public IReadOnlyList<Cell> Cells => _cells;
        /// <summary>
        /// Where it starts on the road.
        /// </summary>
        public float From => _cells[0].From;
        /// <summary>
        /// Where it ends on the road.
        /// </summary>
        public float To => _cells[0].To;
        /// <summary>
        /// The piece where it goes on: in the same row, or across a diagonal into a neighboring row. A piece that ends
        /// in a triangle has none, and vehicles go on from a lane there only by changing lanes. It follows the
        /// baseline, whichever way the vehicles drive.
        /// </summary>
        public Piece Next { get; internal set; }
        /// <summary>
        /// The piece that goes on into this one. A piece that starts in a triangle has none.
        /// </summary>
        public Piece Previous { get; internal set; }

        // Internal
        private readonly List<Cell> _cells = new(2);


        // Content
        internal Piece(PieceKind kind, LaneDirection direction) => (Kind, Direction) = (kind, direction);

        internal static Piece CreateEmpty() => new(PieceKind.Empty, default);

        internal Piece Copy() => new(Kind, Direction);

        internal void Add(Cell cell)
        {
            var isLeft = _cells.Count > 0 && cell.Row.Index < _cells[0].Row.Index;
            _cells.Insert(isLeft ? 0 : _cells.Count, cell);
        }

        /// <summary>
        /// The sides of the piece at a place along the road, from the baseline to the right.
        /// </summary>
        public (float Left, float Right) GetSides(float distance) =>
            (_cells[0].GetSides(this, distance).Left, _cells[_cells.Count - 1].GetSides(this, distance).Right);

        /// <summary>
        /// From the baseline to the middle of the piece, to the right, at a place along the road.
        /// </summary>
        public float GetOffset(float distance)
        {
            var (left, right) = GetSides(distance);
            return (left + right) / 2f;
        }

        internal static void Link(Piece piece, Piece next)
        {
            piece.Next = next;
            next.Previous = piece;
        }
    }

    public enum PieceKind
    {
        Lane,
        /// <summary>
        /// A surface that vehicles do not drive on, such as a hatched area.
        /// </summary>
        Zone,
        /// <summary>
        /// Nothing. Empty pieces lie only outside the lanes and zones, so that the road has no holes.
        /// </summary>
        Empty,
    }

    public enum LaneDirection
    {
        /// <summary>
        /// The way the baseline goes.
        /// </summary>
        Forward,
        Backward,
    }
}
