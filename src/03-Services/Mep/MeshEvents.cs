namespace BlackThunder.UniEngine.Mep
{
    public enum MeshEvents
    {
        /// <summary>
        /// Something about the shape is different. Reported once, when the outermost edit ends.
        /// </summary>
        Shape,
        /// <summary>
        /// The object gave a part of itself to a new object, which is the other one. Reported at once.
        /// </summary>
        Split,
        /// <summary>
        /// Two objects became one. Both hear of it at once, and the one that is disposed is gone.
        /// </summary>
        Merge,
        /// <summary>
        /// A Face beside this Edge or Segment uses the other one instead, because a Vertex was split or merged.
        /// Reported at once to the one that was replaced.
        /// </summary>
        Replace,
    }
}
