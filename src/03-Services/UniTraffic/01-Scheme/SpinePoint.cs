using System;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A place in an Avenue as if its Spine were straight: how far along it, and how far to its right.
    /// </summary>
    public readonly struct SpinePoint : IEquatable<SpinePoint>
    {
        // Front
        public float Along { get; }
        /// <summary>
        /// To the right in the direction of the Spine. To the left it is negative.
        /// </summary>
        public float Side { get; }


        // Content
        public SpinePoint(float along, float side) => (Along, Side) = (along, side);
        public static implicit operator SpinePoint((float Along, float Side) place) => new(place.Along, place.Side);
        public void Deconstruct(out float along, out float side) => (along, side) = (Along, Side);

        public bool Equals(SpinePoint other) => Along.Equals(other.Along) && Side.Equals(other.Side);
        public override bool Equals(object obj) => obj is SpinePoint other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Along, Side);
        public override string ToString() => $"({Along}, {Side})";
    }
}
