using System;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A point at the place that a point of the parent line has there.
    /// </summary>
    public class FollowPoint : Point
    {
        // Front
        public Point Parent { get; }
        public override PointOrigin Origin => Parent.Origin;
        /// <summary>
        /// How far the point lies behind that place along the line, or before it when negative.
        /// </summary>
        public float DeltaPosition
        {
            get => _deltaPosition;
            set
            {
                if (IsDisposed) throw new ObjectDisposedException(nameof(FollowPoint));
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
                if (_deltaPosition == value) return;

                _deltaPosition = value;
                Line.Refresh();
            }
        }

        // Internal
        private float _deltaPosition;


        // Content
        internal FollowPoint(Line line, Point parent) : base(line) => Parent = parent;

        internal override float GetDistance(LinePath path) => Parent.Distance - Line.Offset + _deltaPosition;
    }
}
