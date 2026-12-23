using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // One side of the area of an Avenue, where its white line lies. It ends where the side of the area moves over all
    // at once, because a lane has left there.
    internal class Outline
    {
        // Front --------------------
        public AvenueShape Shape { get; }
        public bool IsLeft { get; }
        public float Length => _stops[_stops.Count - 1].Way;
        public IReadOnlyList<Stop> Stops => _stops;
        // From the smallest to the largest coordinates.
        public (Vector2 Min, Vector2 Max) Box { get; }
        // How far on the right of it the middle of a line lies that is painted inside.
        public float PaintMiddle => (IsLeft ? 1f : -1f) * DesignLine.DefaultWidth / 2f;

        // A bend, with its distance along the outline and its place in the Avenue.
        public readonly struct Stop
        {
            public readonly float Way;
            public readonly Vector2 Position;
            public readonly SpinePoint Place;
            public readonly LaneDirection Direction;
            public DesignPoint Point => AvenueShape.CreatePoint(Position, Place);

            public Stop(float way, Vector2 position, SpinePoint place, LaneDirection direction) =>
                (Way, Position, Place, Direction) = (way, position, place, direction);
        }

        // A place on the outline, with the direction to the outside and the one of the vehicles beside it.
        public readonly struct Foot
        {
            public readonly Stop Stop;
            public readonly Vector2 Outward;
            public readonly Vector2 Driving;
            public float Way => Stop.Way;
            public Vector2 Position => Stop.Position;

            public Foot(Stop stop, Vector2 outward, Vector2 driving) =>
                (Stop, Outward, Driving) = (stop, outward, driving);
        }

        // Internal
        private const float WayTolerance = 0.001f;
        private readonly List<Stop> _stops = new();


        // Content --------------------
        // Construction
        public Outline(
            AvenueShape shape,
            bool isLeft,
            IReadOnlyList<SpinePoint> way,
            IReadOnlyList<LaneDirection> directions)
        {
            (Shape, IsLeft) = (shape, isLeft);
            var (length, next) = (0f, 0);

            foreach (var place in shape.Complete(way))
            {
                while (next < way.Count - 1 && way[next].Along < place.Along) next++;
                var position = shape.GetPosition(place);
                if (_stops.Count > 0) length += Vector2.Distance(_stops[_stops.Count - 1].Position, position);
                _stops.Add(new Stop(length, position, place, directions[next]));
            }

            Box = (
                _stops.Aggregate(_stops[0].Position, (min, stop) => Vector2.Min(min, stop.Position)),
                _stops.Aggregate(_stops[0].Position, (max, stop) => Vector2.Max(max, stop.Position)));
        }

        // Places --------------------
        public Foot GetFoot(float way) => GetFoot(FindLeg(way), way);

        private int FindLeg(float way)
        {
            var (low, high) = (0, _stops.Count - 2);
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                if (_stops[middle].Way <= way) low = middle;
                else high = middle - 1;
            }

            // Two stops can lie at one place.
            while (low > 0 && _stops[low + 1].Way <= _stops[low].Way) low--;
            return low;
        }

        private Foot GetFoot(int leg, float way)
        {
            var (from, to) = (_stops[leg], _stops[leg + 1]);
            if (!(to.Way > from.Way)) return new Foot(from, Vector2.Zero, Vector2.Zero);

            var along = Vector2.Normalize(to.Position - from.Position);
            return new Foot(
                GetStop(leg, way),
                IsLeft ? new Vector2(-along.Y, along.X) : new Vector2(along.Y, -along.X),
                to.Direction == LaneDirection.Forward ? along : -along);
        }

        // The place that is the nearest to a position.
        public Foot GetNearest(Vector2 position)
        {
            var (nearest, leg, way) = (float.PositiveInfinity, 0, 0f);

            for (int i = 0; i < _stops.Count - 1; i++)
            {
                var (from, to) = (_stops[i].Position, _stops[i + 1].Position);
                var lengthSquared = Vector2.DistanceSquared(from, to);
                if (lengthSquared == 0f) continue;
                var rate = Math.Clamp(Vector2.Dot(position - from, to - from) / lengthSquared, 0f, 1f);
                var gap = Vector2.DistanceSquared(position, from + (to - from) * rate);
                if (gap >= nearest) continue;
                (nearest, leg, way) = (gap, i, _stops[i].Way + (_stops[i + 1].Way - _stops[i].Way) * rate);
            }

            return GetFoot(leg, way);
        }

        // One of both ends of the whole outline.
        public Stop GetEnd(bool isStart) => _stops[isStart ? 0 : _stops.Count - 1];

        // Whether a place is the end on one side.
        public bool IsAt(float way, bool isStart) => isStart ? way <= WayTolerance : way >= Length - WayTolerance;

        // Whether the Avenue ends there and does not go on into another one.
        public bool IsOpenAt(float way)
        {
            var isStart = IsAt(way, true);
            if (!isStart && !IsAt(way, false)) return false;
            var along = GetEnd(isStart).Place.Along;
            return along == 0f ? Shape.IsOpen(SpineSide.Start)
                : along == Shape.Avenue.Spine.Length && Shape.IsOpen(SpineSide.End);
        }

        public IEnumerable<Stop> GetStops(float from, float to)
        {
            yield return GetStop(FindLeg(from), from);
            foreach (var stop in _stops)
                if (stop.Way > from + WayTolerance && stop.Way < to - WayTolerance) yield return stop;
            yield return GetStop(FindLeg(to), to);
        }

        private Stop GetStop(int leg, float way)
        {
            var (from, to) = (_stops[leg], _stops[leg + 1]);
            if (Math.Abs(way - from.Way) <= WayTolerance / 10f) return from;
            if (Math.Abs(way - to.Way) <= WayTolerance / 10f) return to;

            var rate = Math.Clamp((way - from.Way) / (to.Way - from.Way), 0f, 1f);
            return new Stop(
                way,
                Vector2.Lerp(from.Position, to.Position, rate),
                (from.Place.Along + (to.Place.Along - from.Place.Along) * rate,
                    from.Place.Side + (to.Place.Side - from.Place.Side) * rate),
                to.Direction);
        }
    }
}
