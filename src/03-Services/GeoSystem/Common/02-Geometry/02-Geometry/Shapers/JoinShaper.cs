using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    /// <summary>
    /// Makes the curve that goes on from the end of one segment and into the end of another. Only the directions come
    /// from the two segments, and the shaped one itself says where the curve starts and ends. So one shaper can have
    /// entries for any number of segments, such as all the lines of a road that go on into another road.
    /// </summary>
    public class JoinShaper : Shaper, IEventSubject<int>, ISourceShaper, IGeoLockable
    {
        // Front
        /// <summary>
        /// The segment that the curve leaves. The shaper owns neither of the two, and ends together with either.
        /// </summary>
        public IReadOnlySegment<Vector2, float> Source { get; }
        /// <summary>
        /// The end at which the curve leaves its source.
        /// </summary>
        public ConnectionSide SourceSide { get; }
        /// <summary>
        /// The segment that the curve goes into.
        /// </summary>
        public IReadOnlySegment<Vector2, float> Target { get; }
        /// <summary>
        /// The end at which the curve goes into its target.
        /// </summary>
        public ConnectionSide TargetSide { get; }

        // Property
        public bool IsDisposed { get; private set; }
        public IEventHub<int> EventHub => _eventHub;

        // Control
        public bool IsLocked { get; set; }

        // Internal
        protected override int RequiredHandleCount => 0;
        IEnumerable<Geometry.IReadOnlySegment> ISourceShaper.Sources => _sources;

        // How far two directions, or a direction and the way between the ends, may differ and still be the same.
        private const double DirectionTolerance = 1e-4d;
        private readonly IReadOnlySegment<Vector2, float>[] _sources;
        private readonly EventHub<int> _eventHub;


        // Content --------------------
        // Construction
        public JoinShaper(
            IReadOnlySegment<Vector2, float> source,
            ConnectionSide sourceSide,
            IReadOnlySegment<Vector2, float> target,
            ConnectionSide targetSide)
        {
            (Source, SourceSide, Target, TargetSide) = (
                source ?? throw new ArgumentNullException(nameof(source)), sourceSide,
                target ?? throw new ArgumentNullException(nameof(target)), targetSide);
            if (source.IsDisposed) throw new ArgumentException("The source is disposed.", nameof(source));
            if (target.IsDisposed) throw new ArgumentException("The target is disposed.", nameof(target));

            _eventHub = new EventHub<int>(this);
            // Both can be ends of the same segment.
            _sources = new[] { source, target }.Distinct().ToArray();
            foreach (var each in _sources)
                each.EventHub.Connect(this)
                    .OnUpdatedWhere(
                        events => (events & (int)GeoEvents.Shape) != 0, () => _eventHub.Update((int)GeoEvents.Shape))
                    .OnDisposing(Dispose);
        }

        // Shape --------------------
        /// <summary>
        /// Where a curve between two positions would turn if it had a single corner: straight on from the first one,
        /// and straight back from the second one. There is no such place when the two do not meet ahead.
        /// </summary>
        public bool TryGetCorner(Vector2 from, Vector2 to, out Vector2 corner)
        {
            corner = default;
            if (IsDisposed || !TryGetDirections(out var start, out var end)) return false;

            var (leaving, arriving) = GetReaches(from, to, start, end);
            if (!IsAhead(leaving) || !IsAhead(arriving)) return false;

            corner = GetAhead(from, start, leaving);
            return UniMath.IsFinite(corner);
        }

        protected override bool TryCreatePositions(
            Vector2 from,
            Vector2 to,
            IReadOnlyList<Vector2> handles,
            float targetLength,
            List<Vector2> positions)
        {
            var distance = UniMath.Distance(from, to);
            if (IsDisposed || !(distance > UniMath.Epsilon)) return false;
            if (!TryGetDirections(out var start, out var end)) return false;

            if (IsStraight(from, to, start, end, distance))
            {
                positions.Add(to);
                return true;
            }

            var (leaving, arriving) = GetReaches(from, to, start, end);
            if (IsAhead(leaving) && IsAhead(arriving) && leaving <= distance && arriving <= distance)
                return BezierSampling.TryCreate(
                    new[] { from, GetAhead(from, start, leaving), to }, targetLength, positions);

            (leaving, arriving) = GetHandleReaches(leaving, arriving, distance);
            return BezierSampling.TryCreate(
                new[] { from, GetAhead(from, start, leaving), GetAhead(to, end, -arriving), to },
                targetLength,
                positions);
        }

        // Where the ends would meet far away or behind, the curve turns right around, and its handles stop where those
        // of a quadratic curve with its corner at the distance between the ends would be. For a half turn that is
        // nearly a half circle. Otherwise the curve only moves over to the side.
        private (double Leaving, double Arriving) GetHandleReaches(double leaving, double arriving, double distance)
        {
            var isTurningAround = leaving > 0d == arriving > 0d;
            return isTurningAround ? (Limit(leaving), Limit(arriving)) : (distance / 2d, distance / 2d);

            double Limit(double reach) => (reach > 0d ? Math.Min(reach, distance) : distance) * 2d / 3d;
        }

        private bool IsStraight(
            Vector2 from, Vector2 to, (double X, double Y) start, (double X, double Y) end, double distance)
        {
            var way = (X: ((double)to.X - from.X) / distance, Y: ((double)to.Y - from.Y) / distance);
            return IsSame(start, way) && IsSame(end, way);

            bool IsSame((double X, double Y) one, (double X, double Y) other) =>
                Math.Abs(Cross(one, other)) <= DirectionTolerance && Dot(one, other) > 0d;
        }

        // How far the corner lies ahead of the first position, and how far it lies before the second one. They are
        // infinite when both directions are the same or opposite.
        private (double Leaving, double Arriving) GetReaches(
            Vector2 from, Vector2 to, (double X, double Y) start, (double X, double Y) end)
        {
            var way = (X: (double)to.X - from.X, Y: (double)to.Y - from.Y);
            var turn = Cross(start, end);
            if (Math.Abs(turn) <= DirectionTolerance)
                return (
                    double.PositiveInfinity,
                    Dot(start, end) < 0d ? double.PositiveInfinity : double.NegativeInfinity);

            return (Cross(way, end) / turn, Cross(start, way) / turn);
        }

        private bool IsAhead(double reach) => reach > 0d && !double.IsInfinity(reach);

        private Vector2 GetAhead(Vector2 position, (double X, double Y) direction, double reach) =>
            new((float)(position.X + direction.X * reach), (float)(position.Y + direction.Y * reach));

        private double Cross((double X, double Y) one, (double X, double Y) other) => one.X * other.Y - one.Y * other.X;

        private double Dot((double X, double Y) one, (double X, double Y) other) => one.X * other.X + one.Y * other.Y;

        // Directions
        private bool TryGetDirections(out (double X, double Y) start, out (double X, double Y) end)
        {
            end = default;
            if (!TryGetOutward(Source, SourceSide, out start) || !TryGetOutward(Target, TargetSide, out var outward))
                return false;

            end = (-outward.X, -outward.Y);
            return true;
        }

        // The way straight on from an end of a segment.
        private bool TryGetOutward(
            IReadOnlySegment<Vector2, float> segment, ConnectionSide side, out (double X, double Y) direction)
        {
            direction = default;
            var hinges = segment.Hinges;
            if (hinges.Count < 2) return false;

            var (before, last) = side == ConnectionSide.From
                ? (hinges[1].Position, hinges[0].Position)
                : (hinges[hinges.Count - 2].Position, hinges[hinges.Count - 1].Position);
            var length = UniMath.Distance(before, last);
            if (!(length > 0d)) return false;

            direction = (((double)last.X - before.X) / length, ((double)last.Y - before.Y) / length);
            return true;
        }

        // Lifetime --------------------
        /// <summary>
        /// Ends the shaper. The segments with an entry of it have no shape until they get another one.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            GeoLock.ThrowIfLocked(this);

            IsDisposed = true;
            foreach (var each in _sources) each.EventHub.Disconnect(this);
            _eventHub.Dispose();
        }
    }
}
