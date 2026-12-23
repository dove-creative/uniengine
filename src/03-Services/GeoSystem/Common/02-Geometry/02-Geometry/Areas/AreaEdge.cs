using System.Numerics;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    /// <summary>
    /// A part of a segment in the outline of an Area, between two distances along the segment.
    /// </summary>
    public readonly struct AreaEdge
    {
        // Front
        public IReadOnlySegment<Vector2, float> Segment { get; }
        public float From { get; }
        /// <summary>
        /// Never smaller than From, whichever way the segment goes around the Area.
        /// </summary>
        public float To { get; }


        // Content
        internal AreaEdge(IReadOnlySegment<Vector2, float> segment, float from, float to) =>
            (Segment, From, To) = (segment, from, to);
        public override string ToString() => $"{From} to {To}";
    }
}
