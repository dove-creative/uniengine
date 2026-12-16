using System;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    public readonly struct AxisPoint : IEquatable<AxisPoint>
    {
        // Front
        public Vector3 Position { get; }
        /// <summary>
        /// The way along the axis from its start.
        /// </summary>
        public float Distance { get; }
        /// <summary>
        /// Whether bars of the other axes stand here, which is so at each mark and at both ends.
        /// </summary>
        public bool IsMark { get; }
        /// <summary>
        /// Whether the axis changes its direction here.
        /// </summary>
        public bool IsCorner { get; }


        // Content
        internal AxisPoint(Vector3 position, float distance, bool isMark, bool isCorner) =>
            (Position, Distance, IsMark, IsCorner) = (position, distance, isMark, isCorner);

        public bool Equals(AxisPoint other) =>
            Position == other.Position
            && Distance == other.Distance
            && IsMark == other.IsMark
            && IsCorner == other.IsCorner;

        public override bool Equals(object obj) => obj is AxisPoint other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Position, Distance, IsMark, IsCorner);

        public override string ToString() =>
            $"{Distance}: {Position}{(IsMark ? ", mark" : "")}{(IsCorner ? ", corner" : "")}";
    }
}
