using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniTraffic
{
    // Where the line of a road goes, as it is or as it would be: straight from one place to another, or as a Bezier
    // curve that some handles pull to them.
    internal class RoadShape
    {
        // Front --------------------
        public Vector2 From { get; }
        public Vector2 To { get; }
        // Empty for a straight one.
        public IReadOnlyList<Vector2> Handles { get; }
        public bool IsStraight => _shaper == null;
        public float Length => IsStraight ? Vector2.Distance(From, To) : Distances[^1];
        // It is straight between two of them.
        public IReadOnlyList<Vector2> Positions => _positions ??= CreatePositions();

        // Internal --------------------
        // The one that a line gets for a handle.
        private static readonly IShaper<Vector2> _quadratic = new QuadraticBezierShaper();
        private static readonly IReadOnlyDictionary<string, float> _noValues = new Dictionary<string, float>();
        // Of the places where a curve that is not quadratic is looked at.
        private const int Samples = 64;
        // How near to an end a place is the end.
        private const float EndTolerance = 0.0001f;
        private readonly IShaper<Vector2> _shaper;
        private readonly IReadOnlyDictionary<string, float> _values;
        private Vector2[] _positions;
        private float[] _distances;
        // Along the curve, for each of its positions.
        private float[] Distances => _distances ??= MeasurePositions();
        private Vector2[] ControlPoints => Handles.Prepend(From).Append(To).ToArray();


        // Content --------------------
        // Construction
        // Without a bend it is straight.
        public RoadShape(Vector2 from, Vector2 to, Vector2? bend = null) : this(
            from, to, bend == null ? null : _quadratic, _noValues,
            bend is { } handle ? new[] { handle } : Array.Empty<Vector2>()) { }

        public RoadShape(Segment line) : this(line.From.Position, line.To.Position, line.ShaperEntry) { }

        private RoadShape(Vector2 from, Vector2 to, ShaperEntry<Vector2> entry) : this(
            from, to, entry?.Shaper,
            entry == null ? _noValues : entry.Values.ToDictionary(each => each.Key, each => each.Value),
            entry?.Handles.Select(handle => handle.Position).ToArray() ?? Array.Empty<Vector2>()) { }

        private RoadShape(
            Vector2 from,
            Vector2 to,
            IShaper<Vector2> shaper,
            IReadOnlyDictionary<string, float> values,
            IReadOnlyList<Vector2> handles) =>
            (From, To, _shaper, _values, Handles) = (from, to, shaper, values, handles);

        // Between other places. The handles stay where they are.
        public RoadShape Move(Vector2 from, Vector2 to) =>
            from == From && to == To ? this : new RoadShape(from, to, _shaper, _values, Handles);

        // The same with other places for the handles.
        public RoadShape Move(Vector2 from, Vector2 to, IReadOnlyList<Vector2> handles) =>
            handles.SequenceEqual(Handles) ? Move(from, to) : new RoadShape(from, to, _shaper, _values, handles);

        // A straight one becomes quadratic.
        public RoadShape Bend(int index, Vector2 handle) => IsStraight
            ? new RoadShape(From, To, handle)
            : new RoadShape(
                From, To, _shaper, _values, Handles.Select((each, i) => i == index ? handle : each).ToArray());

        // What makes a line lie like this, with handles of its own. Null for a straight one.
        public ShaperEntry<Vector2> CreateEntry()
        {
            var entry = _shaper?.CreateEntry();
            foreach (var (name, value) in _values) entry?.Values.Add(name, value);
            foreach (var handle in Handles) entry?.Handles.Add(new ControlHandle<Vector2>(handle));

            return entry;
        }

        public bool IsSame(RoadShape other) => From == other.From && To == other.To && HasSameBend(other);
        public bool HasSameBend(RoadShape other) => _shaper == other._shaper && Handles.SequenceEqual(other.Handles);

        // Whether the line still lies like this. Nobody changes the values of a road.
        public bool IsOf(Segment line)
        {
            var entry = line.ShaperEntry;
            if (From != line.From.Position || To != line.To.Position || _shaper != entry?.Shaper) return false;
            if (Handles.Count != (entry?.Handles.Count ?? 0)) return false;
            for (int i = 0; i < Handles.Count; i++)
                if (Handles[i] != entry.Handles[i].Position) return false;

            return true;
        }

        // Without a shape it has no length.
        private Vector2[] CreatePositions()
        {
            if (IsStraight) return new[] { From, To };
            var positions = new List<Vector2>();
            return _shaper.TryShape(From, To, _values, Handles, positions) && positions.Count > 1
                ? positions.ToArray() : new[] { From, From };
        }

        private float[] MeasurePositions()
        {
            var (distances, distance) = (new float[Positions.Count], 0d);
            for (int i = 1; i < distances.Length; i++)
            {
                distance += UniMath.Distance(Positions[i - 1], Positions[i]);
                distances[i] = (float)distance;
            }

            return distances;
        }

        // Directions --------------------
        // From where the road starts to where it ends. A curve leaves toward its first handle, and arrives from its
        // last one. The length has no meaning then.
        public Vector2 GetWay(SpineSide side)
        {
            if (IsStraight) return To - From;
            var points = ControlPoints;
            return side == SpineSide.Start
                ? points.Skip(1).Select(point => point - From).FirstOrDefault(way => way != default)
                : points.Reverse().Skip(1).Select(point => To - point).FirstOrDefault(way => way != default);
        }

        // Of length 1.
        public Vector2 GetDirection(float along) => Vector2.Normalize(IsStraight || along <= EndTolerance
            ? GetWay(SpineSide.Start)
            : Length - along <= EndTolerance ? GetWay(SpineSide.End) : Divide(along).Front.GetWay(SpineSide.End));

        // Places --------------------
        public Vector2 GetPosition(float along)
        {
            if (IsStraight) return From + Vector2.Normalize(To - From) * along;
            if (along <= EndTolerance) return From;
            return Length - along <= EndTolerance ? To : Divide(along).Front.To;
        }

        public Vector2 GetPosition(float along, float side)
        {
            var way = GetDirection(along);
            return GetPosition(along) + new Vector2(way.Y, -way.X) * side;
        }

        // How far along it the nearest place to a position lies.
        public float Measure(Vector2 position)
        {
            var (nearest, along) = (float.PositiveInfinity, 0f);
            for (int i = 1; i < Positions.Count; i++)
            {
                var (start, way) = (Positions[i - 1], Positions[i] - Positions[i - 1]);
                if (way == default) continue;
                var rate = Math.Clamp(Vector2.Dot(position - start, way) / way.LengthSquared(), 0f, 1f);
                var gap = Vector2.Distance(start + way * rate, position);
                if (gap >= nearest) continue;
                (nearest, along) = (gap, Distances[i - 1] + (Distances[i] - Distances[i - 1]) * rate);
            }

            return along;
        }

        // Both parts together are the same as before.
        public (RoadShape Front, RoadShape Back) Divide(float along)
        {
            if (!IsStraight && _shaper.TrySplit(
                From, To, _values, Handles, along, out var place, out var front, out var back))
                return (new RoadShape(From, place, _shaper, _values, front),
                    new RoadShape(place, To, _shaper, _values, back));

            var middle = From + Vector2.Normalize(To - From) * along;
            return (new RoadShape(From, middle), new RoadShape(middle, To));
        }

        // Bends --------------------
        // The rate of the curve at the place that is nearest to a position, from 0 at its start to 1 at its end. It is
        // how far along the line a place lies only as long as that is straight.
        public float FindRate(Vector2 position)
        {
            var points = ControlPoints;
            var (low, high) = (0f, 1f);
            // Each time only around the nearest one.
            for (int step = 0; step < 3; step++)
            {
                var (start, size) = (low, (high - low) / Samples);
                var nearest = Enumerable.Range(0, Samples + 1).Select(i => start + size * i)
                    .OrderBy(rate => Vector2.DistanceSquared(Evaluate(points, rate), position)).First();
                (low, high) = (Math.Max(nearest - size, 0f), Math.Min(nearest + size, 1f));
            }

            return (low + high) / 2f;
        }

        // Which handle moves the curve most at a rate, and by how much for each unit that it is moved itself. The one
        // of a straight line would be in its middle.
        public (int Index, Vector2 Place, float Weight) FindHandle(float rate)
        {
            if (IsStraight) return (0, (From + To) / 2f, 2f * rate * (1f - rate));

            var degree = Handles.Count + 1;
            return Handles.Select((handle, i) => (Index: i, Place: handle, Weight: GetWeight(i + 1)))
                .OrderByDescending(each => each.Weight).First();

            // Of the polynomials of Bernstein.
            float GetWeight(int index)
            {
                var weight = 1f;
                for (int i = 1; i <= index; i++) weight *= (degree - index + i) / (float)i * rate;
                return weight * MathF.Pow(1f - rate, degree - index);
            }
        }

        private static Vector2 Evaluate(Vector2[] points, float rate)
        {
            var work = points.ToArray();
            for (int count = work.Length - 1; count > 0; count--)
                for (int i = 0; i < count; i++) work[i] = Vector2.Lerp(work[i], work[i + 1], rate);
            return work[0];
        }

        // The least radius of the turns to the left and to the right. It is infinite where the curve does not turn.
        public (float Left, float Right) FindRadii()
        {
            var (left, right) = (float.PositiveInfinity, float.PositiveInfinity);
            if (IsStraight) return (left, right);

            // The first derivative goes along the differences, and the second one along theirs.
            var points = ControlPoints;
            var ways = points.Skip(1).Select((point, i) => (point - points[i]) * (points.Length - 1)).ToArray();
            var turns = ways.Skip(1).Select((way, i) => (way - ways[i]) * (ways.Length - 1)).ToArray();
            foreach (var rate in FindRates())
            {
                var (way, turn) = (Evaluate(ways, rate), Evaluate(turns, rate));
                var (speed, cross) = (way.Length(), way.X * turn.Y - way.Y * turn.X);
                // It turns right around, or begins at its handle.
                if (speed <= EndTolerance) return (0f, 0f);
                if (cross == 0f) continue;
                var radius = speed * speed * speed / MathF.Abs(cross);
                if (cross > 0f) left = Math.Min(left, radius);
                else right = Math.Min(right, radius);
            }

            return (left, right);

            // A quadratic curve turns the most where it is the slowest.
            IEnumerable<float> FindRates()
            {
                if (ways.Length != 2) return Enumerable.Range(0, Samples + 1).Select(i => i / (float)Samples);
                var change = ways[0] - ways[1];
                return new[]
                {
                    change == default ? 0f
                        : Math.Clamp(Vector2.Dot(ways[0], change) / change.LengthSquared(), 0f, 1f),
                };
            }
        }
    }
}
