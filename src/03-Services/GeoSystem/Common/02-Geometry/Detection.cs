namespace BlackThunder.GeoSystem.Geometry
{
    public readonly struct Detection<TPosition>
    {
        public TPosition Position { get; }
        public INode<TPosition> Node { get; }
        public IReadOnlySegment<TPosition> Segment { get; }
        /// <summary>
        /// The handle of the Segment that is there. Whoever draws points and lines does not look at it.
        /// </summary>
        public ControlHandle<TPosition> Handle { get; }


        public Detection(
            TPosition position,
            INode<TPosition> node = null,
            IReadOnlySegment<TPosition> segment = null,
            ControlHandle<TPosition> handle = null)
        {
            Position = position;
            Node = node;
            Segment = segment;
            Handle = handle;
        }
    }
}
