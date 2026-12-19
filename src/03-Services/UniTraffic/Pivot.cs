using System;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Where the baseline runs through the rows of a road: across one row, from its left side at 0 to its right side
    /// at 1. A baseline between two rows is at 0 of the right one.
    /// </summary>
    public readonly struct Pivot : IEquatable<Pivot>
    {
        // Front
        public int Row { get; }
        public float Ratio { get; }


        // Content
        public Pivot(int row, float ratio = 0f)
        {
            if (row < 0) throw new ArgumentOutOfRangeException(nameof(row), row, "A row is not below 0.");
            if (!(ratio >= 0f && ratio <= 1f))
                throw new ArgumentOutOfRangeException(nameof(ratio), ratio, "A ratio lies from 0 to 1.");

            (Row, Ratio) = (row, ratio);
        }

        // Whether a cell in the row starts on the right of the baseline. The rows on the far side of an edit from the
        // baseline are the ones that move.
        internal bool HasOnRight(int row) => row > Row || (row == Row && Ratio == 0f);

        // Whether the baseline runs through a cell in the row, not along one of its sides.
        internal bool RunsThrough(int row) => row == Row && Ratio > 0f && Ratio < 1f;

        public bool Equals(Pivot other) => Row == other.Row && Ratio.Equals(other.Ratio);
        public override bool Equals(object obj) => obj is Pivot other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Row, Ratio);
        public override string ToString() => $"({Row}, {Ratio})";
    }
}
