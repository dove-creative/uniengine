using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// A line of numbers. The rotation says whether one goes the way of the segment.
    /// </summary>
    internal class ScalarSpace : ISegmentSpace<float, bool>
    {
        public static ScalarSpace Instance { get; } = new();


        public bool IsFinite(float position) => Location.IsFinite(position);
        public double GetDistanceSquared(float from, float to) => ((double)to - from) * ((double)to - from);
        public bool GetRotation(float from, float to) => true;
        public bool Reverse(bool rotation) => !rotation;
        public float Lerp(float from, float to, double rate) => (float)(from + ((double)to - from) * rate);
        public double GetNearestRate(float from, float to, float position) =>
            ((double)position - from) / ((double)to - from);
    }
}
