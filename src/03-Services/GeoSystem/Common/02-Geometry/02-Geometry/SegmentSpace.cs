using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    /// <summary>
    /// The plane, with rotations in degrees from +X to +Y.
    /// </summary>
    public class SegmentSpace : ISegmentSpace<Vector2, float>
    {
        // Front
        public static SegmentSpace Instance { get; } = new();


        // Content
        private SegmentSpace() { }

        public bool IsFinite(Vector2 position) => UniMath.IsFinite(position);

        public double GetDistanceSquared(Vector2 from, Vector2 to)
        {
            var x = (double)to.X - from.X;
            var y = (double)to.Y - from.Y;
            return x * x + y * y;
        }

        public float GetRotation(Vector2 from, Vector2 to) => UniMath.Rotation(from, to);
        public float Reverse(float rotation) => rotation + 180f;

        public Vector2 Lerp(Vector2 from, Vector2 to, double rate) => UniMath.Lerp(from, to, rate);

        public double GetNearestRate(Vector2 from, Vector2 to, Vector2 position)
        {
            var x = (double)to.X - from.X;
            var y = (double)to.Y - from.Y;
            return (((double)position.X - from.X) * x + ((double)position.Y - from.Y) * y) / (x * x + y * y);
        }
    }
}
