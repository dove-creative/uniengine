using System;

namespace BlackThunder.GeoSystem.Geometry
{
    public enum LocationKind
    {
        Distance,
        Rate,
    }

    public readonly struct Location : IEquatable<Location>
    {
        // Front
        public bool IsForward => !_isBackward;
        public LocationKind Kind { get; }
        public float Value { get; }

        // Internal
        private readonly bool _isBackward;


        // Content
        public Location(float value, LocationKind kind = LocationKind.Distance, bool isForward = true)
        {
            if (kind != LocationKind.Distance && kind != LocationKind.Rate)
                throw new ArgumentOutOfRangeException(nameof(kind));

            Value = value;
            Kind = kind;
            _isBackward = !isForward;
        }

        public float ToDistance(float segmentLength)
        {
            var distance = Kind == LocationKind.Distance ? Value : Value * segmentLength;
            return IsForward ? distance : segmentLength - distance;
        }

        public float ToRate(float segmentLength) => ToDistance(segmentLength) / segmentLength;

        internal bool TryResolve(float length, float epsilon, out float distance)
        {
            ValidateEpsilon(epsilon);
            return TryGetDistance(length, epsilon, out distance);
        }

        // The distance from the start of a segment, as long as the place lies on it.
        internal bool TryGetDistance(float length, float epsilon, out float distance)
        {
            distance = ToDistance(length);
            if (!IsFinite(length) || length < 0f || !IsFinite(distance)
                || distance < -epsilon || distance > (double)length + epsilon)
            {
                distance = default;
                return false;
            }

            distance = System.Math.Clamp(distance, 0f, length);
            return true;
        }

        internal static void ValidateEpsilon(float epsilon)
        {
            if (!IsFinite(epsilon) || epsilon < 0f) throw new ArgumentOutOfRangeException(nameof(epsilon));
        }

        internal static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public bool Equals(Location other) =>
            IsForward == other.IsForward && Kind == other.Kind && Value.Equals(other.Value);
        public override bool Equals(object obj) => obj is Location other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(IsForward, Kind, Value);
        public static bool operator ==(Location left, Location right) => left.Equals(right);
        public static bool operator !=(Location left, Location right) => !left.Equals(right);
        public override string ToString() => $"[{(IsForward ? "From" : "To")}, {Kind}, {Value}]";
    }
}
