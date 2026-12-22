namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// How a space measures and turns. A segment is made of straight pieces, so that this is all it needs to answer
    /// for every place between its hinges.
    /// </summary>
    public interface ISegmentSpace<TPosition, TRotation>
    {
        bool IsFinite(TPosition position);
        double GetDistanceSquared(TPosition from, TPosition to);

        /// <summary>
        /// The rotation of what goes straight from one position to another one.
        /// </summary>
        TRotation GetRotation(TPosition from, TPosition to);

        /// <summary>
        /// The rotation of what goes the same way back.
        /// </summary>
        TRotation Reverse(TRotation rotation);

        TPosition Lerp(TPosition from, TPosition to, double rate);

        /// <summary>
        /// The rate at which the line through both ends comes nearest to a position, also beyond the ends.
        /// </summary>
        double GetNearestRate(TPosition from, TPosition to, TPosition position);
    }
}
