namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A lane as it is written in a Template.
    /// </summary>
    public readonly struct LaneData
    {
        // Front
        /// <summary>
        /// How far the middle of the lane lies to the right of the Spine. To the left it is negative.
        /// </summary>
        public float DeltaPosition { get; }
        public LaneDirection Direction { get; }
        public float Width { get; }


        // Content
        public LaneData(float deltaPosition, LaneDirection direction, float width) =>
            (DeltaPosition, Direction, Width) = (deltaPosition, direction, width);
    }
}
