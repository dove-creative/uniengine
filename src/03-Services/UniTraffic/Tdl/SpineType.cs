namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// How the Spine of a road is drawn. A straight one only needs its two ends, and a quadratic Bezier curve is also
    /// pulled to a place between them.
    /// </summary>
    public enum SpineType { Straight, Quadratic }
}
