namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// The line along a side of a piece that is not empty, over a stretch of the road: between two pieces, or where
    /// nothing lies beside it. It runs along a side of a row, or along a diagonal.
    /// </summary>
    public class Border
    {
        // Front
        /// <summary>
        /// The piece on its left, if any.
        /// </summary>
        public Piece Left { get; }
        /// <summary>
        /// The piece on its right, if any.
        /// </summary>
        public Piece Right { get; }
        /// <summary>
        /// Where the border starts on the road.
        /// </summary>
        public float From { get; }
        /// <summary>
        /// Where the border ends on the road.
        /// </summary>
        public float To { get; }
        public LineKind Kind { get; }
        /// <summary>
        /// The way it moves over along a diagonal. Along a side of a row it stays where it is.
        /// </summary>
        public Cap Cap { get; }
        /// <summary>
        /// Whether vehicles may change lanes over it.
        /// </summary>
        public bool CanCross => Kind == LineKind.Dashed;


        // Content
        internal Border(Piece left, Piece right, float from, float to, Cap cap)
        {
            (Left, Right, From, To, Cap) = (left, right, from, to, cap);
            Kind = GetKind(left, right);
        }

        internal static LineKind GetKind(Piece left, Piece right) =>
            left?.Kind != PieceKind.Lane || right?.Kind != PieceKind.Lane ? LineKind.Solid
                : left.Direction == right.Direction ? LineKind.Dashed
                : LineKind.Center;

        /// <summary>
        /// From the baseline to the line, to the right, at a place along the road.
        /// </summary>
        public float GetOffset(float distance) =>
            Left != null ? Left.GetSides(distance).Right : Right.GetSides(distance).Left;
    }

    /// <summary>
    /// The line on a border. One rule decides it on every road for now.
    /// </summary>
    public enum LineKind
    {
        /// <summary>
        /// At an outer side of the road, and along a zone.
        /// </summary>
        Solid,
        /// <summary>
        /// Between two lanes that go the same way.
        /// </summary>
        Dashed,
        /// <summary>
        /// Between two lanes that go opposite ways.
        /// </summary>
        Center,
    }
}
