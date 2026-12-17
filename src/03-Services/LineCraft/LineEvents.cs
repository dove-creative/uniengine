namespace BlackThunder.LineCraft
{
    public enum LineEvents
    {
        /// <summary>
        /// The points are at other places, or there are others.
        /// </summary>
        Points,
        /// <summary>
        /// Everything that follows the line has heard of its new points. Comes once after each change.
        /// </summary>
        Settled,
    }
}
