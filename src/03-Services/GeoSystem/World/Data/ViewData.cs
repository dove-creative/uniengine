using System;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// A step of a Route: a whole Segment, or the clip of it between two places. IsForward tells how the Route leads
    /// along that Segment or that clip.
    /// </summary>
    public readonly struct ViewData : IEquatable<ViewData>
    {
        // Front
        public ulong Source { get; }
        public bool IsForward { get; }
        public bool IsClip { get; }
        public Location From { get; }
        public Location To { get; }


        // Content
        public ViewData(ulong source, bool isForward) : this() => (Source, IsForward) = (source, isForward);
        public ViewData(ulong source, bool isForward, Location from, Location to) =>
            (Source, IsForward, IsClip, From, To) = (source, isForward, true, from, to);

        public bool Equals(ViewData other) =>
            Source == other.Source && IsForward == other.IsForward && IsClip == other.IsClip
            && From == other.From && To == other.To;
        public override bool Equals(object obj) => obj is ViewData other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Source, IsForward, IsClip, From, To);
    }
}
