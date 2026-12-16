using System;
using System.Numerics;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Mathematics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.Geometry.Spatial
{
    // A direction alone leaves the turn around the line open, so Up decides it. The rotation has X along the line and
    // Y as near to Up as possible.
    public class LinearSegment : LinearSegment<Vector3, Quaternion>
    {
        // Control
        public Vector3 Up
        {
            get => _up;
            set
            {
                ThrowIfDisposed();
                if (!UniMath.IsFinite(value) || value == Vector3.Zero)
                    throw new ArgumentOutOfRangeException(nameof(value));
                if (_up == value) return;

                _up = value;
                UpdateShape();
                OnUpdated((int)GeoEvents.Shape);
            }
        }

        // Internal
        private const float ParallelSine = 0.001f;
        private Vector3 _up = Vector3.UnitY;
        private Vector3 _start;
        private Vector3 _end;
        private Quaternion _rotation;
        private Quaternion _backwardRotation;


        // Content --------------------
        // Construction
        public LinearSegment() { }
        public LinearSegment(INode<Vector3> from, INode<Vector3> to)
        {
            try
            {
                if (from != null) ConnectNode(ConnectionSide.From, from);
                if (to != null) ConnectNode(ConnectionSide.To, to);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Shape
        protected override void UpdateShape()
        {
            if (From == null || To == null)
            {
                Length = 0f;
                return;
            }

            (_start, _end) = (From.Position, To.Position);
            var length = UniMath.Distance(_start, _end);
            Length = (float)length;
            if (length == 0d) return;

            var forward = new Vector3(
                (float)(((double)_end.X - _start.X) / length),
                (float)(((double)_end.Y - _start.Y) / length),
                (float)(((double)_end.Z - _start.Z) / length));
            var side = GetSide(forward);
            var up = Vector3.Cross(side, forward);

            _rotation = CreateRotation(forward, up, side);
            _backwardRotation = CreateRotation(-forward, up, -side);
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

        private Quaternion CreateRotation(Vector3 x, Vector3 y, Vector3 z) =>
            Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                x.X, x.Y, x.Z, 0f,
                y.X, y.Y, y.Z, 0f,
                z.X, z.Y, z.Z, 0f,
                0f, 0f, 0f, 1f)));

        // Queries
        public override bool TryGetLocation(
            Vector3 position,
            float startDistance,
            float endDistance,
            out Location location,
            out double errorSquared,
            bool isForward = true,
            DistanceType distanceType = DistanceType.Length,
            float? epsilon = null)
        {
            ThrowIfDisposed();
            var query = new LocationQuery(Length, startDistance, endDistance,
                isForward, distanceType, epsilon ?? Epsilon);

            if (query.HasValidLength && UniMath.IsFinite(position))
            {
                var (x, y, z) = ((double)_end.X - _start.X, (double)_end.Y - _start.Y, (double)_end.Z - _start.Z);
                var along = ((double)position.X - _start.X) * x
                    + ((double)position.Y - _start.Y) * y
                    + ((double)position.Z - _start.Z) * z;
                var distance = Math.Clamp(along / Length, query.MinDistance, query.MaxDistance);
                var error = UniMath.Distance(position, UniMath.Lerp(_start, _end, distance / Length));
                query.Consider(distance, error * error);
            }

            return query.TryGetResult(out location, out errorSquared);
        }

        public override bool TryGetTransform(
            Location location,
            out Vector3 position,
            out Quaternion rotation,
            float? epsilon = null)
        {
            var success = TryGetTransform(location, out var transform, epsilon);
            (position, rotation) = (transform.Position, transform.Rotation);
            return success;
        }

        public bool TryGetTransform(Location location, out Transform3D transform, float? epsilon = null)
        {
            ThrowIfDisposed();
            var tolerance = epsilon ?? Epsilon;
            Location.ValidateEpsilon(tolerance);
            transform = default;
            if (From == null || To == null || Length <= tolerance
                || !location.TryResolve(Length, tolerance, out var distance)) return false;

            transform = new Transform3D(
                UniMath.Lerp(_start, _end, (double)distance / Length),
                location.IsForward ? _rotation : _backwardRotation);
            return true;
        }
    }
}
