using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A point that has its own location on the segment of its line.
    /// </summary>
    public class ActualPoint : Point, IDisposable
    {
        // Front
        public override PointOrigin Origin { get; }
        /// <summary>
        /// Only a point that was added can be moved. The line keeps the others at its ends and corners.
        /// </summary>
        public Location Location
        {
            get => _location;
            set
            {
                ThrowIfFixed();
                Validate(value);
                if (_location == value) return;

                SetLocation(value);
                Line.Refresh();
            }
        }
        /// <summary>
        /// The point as a part of GeoSystem, which other segments can be connected to. It goes where the point goes.
        /// Only a point on a segment in space has it.
        /// </summary>
        public Hold<Vector3, Quaternion> Hold
        {
            get
            {
                if (IsDisposed) throw new ObjectDisposedException(nameof(ActualPoint));
                if (_hold is { IsDisposed: false }) return _hold;
                if (Line.Segment is not IReadOnlySegment<Vector3, Quaternion> segment)
                    throw new InvalidOperationException("A point on a planar segment has no Hold.");

                _hold = new Hold<Vector3, Quaternion>();
                _hold.MoveTo(segment, _location);
                return _hold;
            }
        }

        // Internal
        private Location _location;
        private Hold<Vector3, Quaternion> _hold;


        // Content --------------------
        // Construction
        internal ActualPoint(Line line, Location location, PointOrigin origin) : base(line)
        {
            Validate(location);
            (_location, Origin) = (location, origin);
        }

        private static void Validate(Location location)
        {
            if (float.IsNaN(location.Value) || float.IsInfinity(location.Value))
                throw new ArgumentOutOfRangeException(nameof(location));
        }

        // Place
        internal override float GetDistance(LinePath path) => _location.ToDistance(path.Length);

        internal void SetLocation(Location location)
        {
            if (_location == location) return;

            _location = location;
            if (_hold is { IsDisposed: false })
                _hold.MoveTo((IReadOnlySegment<Vector3, Quaternion>)Line.Segment, location);
        }

        // Lifetime
        private void ThrowIfFixed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(ActualPoint));
            if (Origin != PointOrigin.Added)
                throw new InvalidOperationException("The line decides about the points at its ends and corners.");
        }

        internal override void Release()
        {
            base.Release();
            _hold?.Dispose();
        }

        /// <summary>
        /// Takes the point off its line.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            ThrowIfFixed();
            Line.Remove(this);
        }
    }
}
