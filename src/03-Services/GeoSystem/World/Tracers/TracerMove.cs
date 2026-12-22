namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// How far a Tracer of an ECS World has to go, and what became of it.
    /// </summary>
    public struct TracerMove
    {
        // Front
        public ulong Tracer { get; set; }
        public float Distance { get; set; }

        // Results
        /// <summary>
        /// Whether the Tracer could move. One that is derailed or taken out by an open edit cannot.
        /// </summary>
        public bool HasMoved { get; set; }
        /// <summary>
        /// The way that is left, because the Tracer reached an end or could not move.
        /// </summary>
        public float Remaining { get; set; }


        // Content
        public TracerMove(ulong tracer, float distance) =>
            (Tracer, Distance, HasMoved, Remaining) = (tracer, distance, false, distance);
    }
}
