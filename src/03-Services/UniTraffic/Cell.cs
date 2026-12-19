using System;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A stretch of a row. A transition cell has a diagonal that splits it into two pieces: the border between them
    /// moves across the row from one of its sides to the other, in the shape of the cap.
    /// </summary>
    public class Cell
    {
        // Front
        public Row Row { get; }
        /// <summary>
        /// Where the cell starts on the road.
        /// </summary>
        public float From { get; }
        /// <summary>
        /// Where the cell ends on the road.
        /// </summary>
        public float To { get; internal set; }
        /// <summary>
        /// The way the diagonal runs, or null for a cell that is one piece.
        /// </summary>
        public Slant? Slant { get; }
        /// <summary>
        /// The shape of the diagonal.
        /// </summary>
        public Cap Cap { get; }
        /// <summary>
        /// The piece along the left side of the row, or the whole cell without a diagonal.
        /// </summary>
        public Piece Left { get; private set; }
        /// <summary>
        /// The piece along the right side of the row. Without a diagonal it is the same as the left one.
        /// </summary>
        public Piece Right { get; private set; }


        // Content
        internal Cell(Row row, float from, float to, Slant? slant = null, Cap cap = Cap.Smooth) =>
            (Row, From, To, Slant, Cap) = (row, from, to, slant, cap);

        internal void Fill(Piece piece) => Fill(piece, piece);

        internal void Fill(Piece left, Piece right)
        {
            (Left, Right) = (left, right);
            left.Add(this);
            if (right != left) right.Add(this);
        }

        // Where one of its pieces lies at a place along the road, from the baseline to the right.
        internal (float Left, float Right) GetSides(Piece piece, float distance)
        {
            var road = Row.Road;
            var (left, right) = (road.GetLine(Row.Index), road.GetLine(Row.Index + 1));
            if (Slant == null) return (left, right);

            var ratio = Math.Clamp((distance - From) / (To - From), 0f, 1f);
            if (Cap == Cap.Smooth) ratio *= ratio * (3f - 2f * ratio);

            var diagonal = Slant == UniTraffic.Slant.Right
                ? left + (right - left) * ratio
                : right + (left - right) * ratio;
            return piece == Left ? (left, diagonal) : (diagonal, right);
        }
    }

    /// <summary>
    /// The way the diagonal of a transition cell runs along the road.
    /// </summary>
    public enum Slant
    {
        /// <summary>
        /// ╲: from the left side of the row to its right side. The left piece grows, and the right one shrinks.
        /// </summary>
        Right,
        /// <summary>
        /// ╱: from the right side of the row to its left side. The left piece shrinks, and the right one grows.
        /// </summary>
        Left,
    }

    /// <summary>
    /// The shape of a diagonal.
    /// </summary>
    public enum Cap
    {
        /// <summary>
        /// Along a soft curve.
        /// </summary>
        Smooth,
        /// <summary>
        /// Along a straight slant.
        /// </summary>
        Linear,
    }
}
