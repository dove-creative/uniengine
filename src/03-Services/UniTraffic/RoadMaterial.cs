namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// The material numbers of the meshes of roads and junctions. V goes along the road or the painted line, and U
    /// across it, both as long as they are.
    /// </summary>
    public enum RoadMaterial
    {
        Pavement,
        /// <summary>
        /// The area of a zone, such as a hatching.
        /// </summary>
        Zone,
        /// <summary>
        /// A solid line at an outer side of the road.
        /// </summary>
        White,
        /// <summary>
        /// A line between lanes that go the same way. Its mesh has no gaps, so its texture has to make them.
        /// </summary>
        WhiteDashed,
        /// <summary>
        /// The center line, and the solid lines along a zone.
        /// </summary>
        Yellow,
        /// <summary>
        /// A line that shows the way through a junction. Like WhiteDashed it has no gaps.
        /// </summary>
        WhiteGuide,
    }
}
