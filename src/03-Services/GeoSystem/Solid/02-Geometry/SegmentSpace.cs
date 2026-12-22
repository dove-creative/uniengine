using System;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry.Solid
{
    /// <summary>
    /// The three-dimensional space. X of a rotation points along the way, and Y as near to Up as it can.
    /// </summary>
    public class SegmentSpace : ISegmentSpace<Vector3, Quaternion>
    {
        // Front
        public Vector3 Up
        {
            get => _up;
            set
            {
                if (!UniMath.IsFinite(value) || value == Vector3.Zero)
                    throw new ArgumentOutOfRangeException(nameof(value));
                _up = value;
            }
        }

        // Internal
        private const float ParallelSine = 0.001f;
        private static readonly Quaternion HalfTurn = new(0f, 1f, 0f, 0f);
        private Vector3 _up = Vector3.UnitY;


        // Content
        public bool IsFinite(Vector3 position) => UniMath.IsFinite(position);

        public double GetDistanceSquared(Vector3 from, Vector3 to)
        {
            var x = (double)to.X - from.X;
            var y = (double)to.Y - from.Y;
            var z = (double)to.Z - from.Z;
            return x * x + y * y + z * z;
        }

        public Quaternion GetRotation(Vector3 from, Vector3 to)
        {
            var length = UniMath.Distance(from, to);

            var forward = new Vector3(
                (float)(((double)to.X - from.X) / length),
                (float)(((double)to.Y - from.Y) / length),
                (float)(((double)to.Z - from.Z) / length));
            var side = GetSide(forward);
            var up = Vector3.Cross(side, forward);

            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                forward.X, forward.Y, forward.Z, 0f,
                up.X, up.Y, up.Z, 0f,
                side.X, side.Y, side.Z, 0f,
                0f, 0f, 0f, 1f)));
        }

        // A line parallel to Up has no side of its own, so another axis takes the place of Up.
        private Vector3 GetSide(Vector3 forward)
        {
            foreach (var up in new[] { Vector3.Normalize(_up), Vector3.UnitZ })
            {
                var side = Vector3.Cross(forward, up);
                if (side.Length() > ParallelSine) return Vector3.Normalize(side);
            }

            return Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        }

        // Around Y, which keeps its direction.
        public Quaternion Reverse(Quaternion rotation) => rotation * HalfTurn;

        public Vector3 Lerp(Vector3 from, Vector3 to, double rate) => UniMath.Lerp(from, to, rate);

        public double GetNearestRate(Vector3 from, Vector3 to, Vector3 position)
        {
            var x = (double)to.X - from.X;
            var y = (double)to.Y - from.Y;
            var z = (double)to.Z - from.Z;
            return (((double)position.X - from.X) * x + ((double)position.Y - from.Y) * y
                + ((double)position.Z - from.Z) * z) / (x * x + y * y + z * z);
        }
    }
}
