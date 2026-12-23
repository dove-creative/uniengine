namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A line that is painted on the ground.
    /// </summary>
    public class DesignLine
    {
        // Front
        public RoadMaterial Material { get; }
        public DesignPath Path { get; }
        public float Width { get; }
        /// <summary>
        /// How far to the right of the Path the middle of the paint lies. The outer lines of an Avenue lie inside of it
        /// with their whole width.
        /// </summary>
        public float Middle { get; }
        /// <summary>
        /// Whether it goes along the outline of an area. Where other Designs lie on that part of the outline, it is not
        /// painted.
        /// </summary>
        public bool IsOuter { get; }

        // Internal
        internal const float DefaultWidth = 0.15f;


        // Content
        internal DesignLine(RoadMaterial material, DesignPath path, float middle, float width, bool isOuter) =>
            (Material, Path, Middle, Width, IsOuter) = (material, path, middle, width, isOuter);
    }
}
