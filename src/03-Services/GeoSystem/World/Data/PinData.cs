using System;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// What a Hold is pinned to: a Node, a place on a Segment, or nothing yet.
    /// </summary>
    public readonly struct PinData : IEquatable<PinData>
    {
        // Front
        public ulong Node { get; }
        public ulong Segment { get; }
        public Location Location { get; }


        // Content
        public PinData(ulong node) : this() => Node = node;
        public PinData(ulong segment, Location location) : this() => (Segment, Location) = (segment, location);

        public bool Equals(PinData other) =>
            Node == other.Node && Segment == other.Segment && Location == other.Location;
        public override bool Equals(object obj) => obj is PinData other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Node, Segment, Location);
    }
}
