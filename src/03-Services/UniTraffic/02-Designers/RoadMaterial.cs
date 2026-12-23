namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// What the parts of a Design are, and the material numbers of their meshes. The UVs are the Pattern, in the units
    /// of the ground.
    /// </summary>
    public enum RoadMaterial
    {
        Pavement,
        /// <summary>
        /// Pavement without a lane, between lanes that go the same way.
        /// </summary>
        WhiteHatch,
        /// <summary>
        /// Pavement without a lane, between lanes that go opposite ways.
        /// </summary>
        YellowHatch,
        /// <summary>
        /// A solid line at an outer side of an Avenue, and along a white hatching.
        /// </summary>
        White,
        /// <summary>
        /// A line between lanes that go the same way. Its mesh has no gaps, so its texture has to make them.
        /// </summary>
        WhiteDashed,
        /// <summary>
        /// The center line between lanes that go opposite ways, and the solid lines along a yellow hatching.
        /// </summary>
        Yellow,
        /// <summary>
        /// A line that shows the way through a junction. Like WhiteDashed it has no gaps.
        /// </summary>
        WhiteGuide,
    }
}
