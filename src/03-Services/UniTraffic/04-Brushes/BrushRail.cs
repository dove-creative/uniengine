using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // The line of a road from one of its ends, to find where the edges of two roads part, however both are bent.
    internal class BrushRail
    {
        // Front
        public float Length => _distances[^1];

        // Internal
        private const float Step = 0.5f;
        private const float GapTolerance = 0.0001f;
        private readonly IReadOnlyList<Vector2> _places;
        // Where the line turns, half of the way to the next leg.
        private readonly Vector2[] _ways;
        private readonly float[] _distances;


        // Content --------------------
        public BrushRail(RoadShape shape, SpineSide from)
        {
            var places = shape.Positions.Where((place, i) => i == 0 || place != shape.Positions[i - 1]).ToArray();
            if (from == SpineSide.End) Array.Reverse(places);
            _places = places;
            _distances = new float[places.Length];
            for (int i = 1; i < places.Length; i++)
                _distances[i] = _distances[i - 1] + Vector2.Distance(places[i - 1], places[i]);

            var legs = places.Skip(1).Select((place, i) => Vector2.Normalize(place - places[i])).ToArray();
            _ways = legs.Length == 0 ? new[] { Vector2.UnitX }
                : places.Select((_, i) => Normalize(legs[Math.Max(i - 1, 0)] + legs[Math.Min(i, legs.Length - 1)],
                    legs[Math.Min(i, legs.Length - 1)])).ToArray();
        }

        private static Vector2 Normalize(Vector2 way, Vector2 other) =>
            way.LengthSquared() < GapTolerance ? other : Vector2.Normalize(way);

        // Places --------------------
        public Vector2 GetWay(float along)
        {
            if (_places.Count < 2) return _ways[0];
            var (leg, rate) = Find(along);
            return Normalize(Vector2.Lerp(_ways[leg], _ways[leg + 1], Math.Clamp(rate, 0f, 1f)), _ways[leg]);
        }

        // To the right of the line. Behind both ends it goes straight on.
        public Vector2 GetPlace(float along, float side = 0f)
        {
            var way = GetWay(along);
            var beside = new Vector2(way.Y, -way.X) * side;
            if (_places.Count < 2) return _places[0] + beside;
            var (leg, rate) = Find(along);
            return _places[leg] + (_places[leg + 1] - _places[leg]) * rate + beside;
        }

        private (int Leg, float Rate) Find(float along)
        {
            var leg = Array.BinarySearch(_distances, along);
            leg = Math.Clamp(leg >= 0 ? leg : ~leg - 1, 0, _places.Count - 2);
            return (leg, (along - _distances[leg]) / (_distances[leg + 1] - _distances[leg]));
        }

        // Where a place lies along the line and to the right of it.
        public (float Along, float Side) Measure(Vector2 place)
        {
            var (nearest, found) = (float.PositiveInfinity, (0f, 0f));
            for (int i = 1; i < _places.Count; i++)
            {
                var (from, length) = (_places[i - 1], _distances[i] - _distances[i - 1]);
                var (way, offset) = ((_places[i] - from) / length, place - from);
                var (along, side) = (Vector2.Dot(offset, way), Vector2.Dot(offset, new Vector2(way.Y, -way.X)));
                var on = Math.Clamp(along,
                    i == 1 ? float.NegativeInfinity : 0f, i == _places.Count - 1 ? float.PositiveInfinity : length);
                var gap = Vector2.Distance(from + way * on, place);
                if (gap >= nearest) continue;
                (nearest, found) = (gap, (_distances[i - 1] + on, on == along ? side : side < 0f ? -gap : gap));
            }

            return found;
        }

        // Search --------------------
        // From where on this road lies beside another one with an edge that begins inside of it, and stays there for a
        // while. Both edges are given to the right of the lines. Null when it does not get out.
        public (float Along, float Other)? FindParting(
            float side, BrushRail other, float otherSide, bool isRight, float least)
        {
            float? found = null;
            var last = 0f;
            for (int i = 0; ; i++)
            {
                var along = Math.Min(i * Step, Length);
                if (GetGap(along) < -GapTolerance) found = null;
                else if (found == null) found = i == 0 ? 0f : Narrow(last, along);
                if (found is { } from && (along - from >= least || along == Length))
                    return along - from >= least ? (from, other.Measure(GetPlace(from, side)).Along) : null;
                if (along == Length) return null;
                last = along;
            }

            float GetGap(float along)
            {
                var beside = other.Measure(GetPlace(along, side)).Side;
                return isRight ? beside - otherSide : otherSide - beside;
            }

            float Narrow(float from, float to)
            {
                while (to - from > GapTolerance)
                {
                    var middle = (from + to) / 2f;
                    if (middle <= from || middle >= to) break;
                    if (GetGap(middle) < 0f) from = middle;
                    else to = middle;
                }

                return to;
            }
        }

        // To which side of another line this one leads that starts beside it. Null when it stays there.
        public bool? FindSide(BrushRail other, float start, float least)
        {
            for (int i = 1; (i - 1) * Step < Length; i++)
            {
                var gap = other.Measure(GetPlace(Math.Min(i * Step, Length))).Side - start;
                if (MathF.Abs(gap) >= least) return gap > 0f;
            }

            return null;
        }
    }
}
