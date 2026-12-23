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
    /// Makes the way beside another segment, from one place along it to a later one. The values of an entry say how far
    /// to the right it lies at both ends, and it moves over between them. The shaper follows its source and puts the
    /// ends of the shaped segments to their places. It can have entries for any number of them.
    /// </summary>
    public class OffsetShaper : IShaper<Vector2>, IEventSubject<int>, ISourceShaper, IGeoLockable
    {
        // Front --------------------
        // Values
        /// <summary>
        /// Where the way starts, as a distance along the source. It has to be given.
        /// </summary>
        public const string From = nameof(From);
        /// <summary>
        /// Where the way ends, as a distance along the source. It has to be given and to lie behind From.
        /// </summary>
        public const string To = nameof(To);
        /// <summary>
        /// How far to the right of the source the way starts. It has to be given.
        /// </summary>
        public const string FromSide = nameof(FromSide);
        /// <summary>
        /// How far to the right of the source the way ends. It has to be given.
        /// </summary>
        public const string ToSide = nameof(ToSide);
        /// <summary>
        /// How the way moves over: evenly with 0, which it does without a value, and with 1 it leaves and arrives in
        /// the direction of the source.
        /// </summary>
        public const string Smooth = nameof(Smooth);

        // Shape
        /// <summary>
        /// The segment that the way follows. The shaper does not own it, and ends together with it.
        /// </summary>
        public IReadOnlySegment<Vector2, float> Source { get; }
        public bool MovesEnds => true;

        // Property
        public bool IsDisposed { get; private set; }
        public IEventHub<int> EventHub => _eventHub;

        // Control
        public bool IsLocked { get; set; }

        // Internal
        // How much a place may lie behind the end of the source, for each unit of its length.
        private const float LengthTolerance = 0.00001f;
        // How near two positions are one, for each unit of the length. It is more than a distance is off by as a float.
        private const float MergeTolerance = 0.000001f;
        // How far from a corner the way begins to lean, for each unit that the corner is shifted along the leg.
        private const double LeaningLength = 2d;
        // A sharper turn of the source would put its corner without end.
        private const double LongestCorner = 4d;
        private readonly EventHub<int> _eventHub;
        IEnumerable<Geometry.IReadOnlySegment> ISourceShaper.Sources => new[] { Source };


        // Content --------------------
        // Construction
        public OffsetShaper(IReadOnlySegment<Vector2, float> source)
        {
            Source = source ?? throw new ArgumentNullException(nameof(source));
            if (source.IsDisposed) throw new ArgumentException("The source is disposed.", nameof(source));

            _eventHub = new EventHub<int>(this);
            source.EventHub.Connect(this)
                .OnUpdatedWhere(
                    events => (events & (int)GeoEvents.Shape) != 0, () => _eventHub.Update((int)GeoEvents.Shape))
                .OnDisposing(Dispose);
        }

        // Shape --------------------
        public bool TryShape(
            Vector2 from,
            Vector2 to,
            IReadOnlyDictionary<string, float> values,
            IReadOnlyList<Vector2> handles,
            ICollection<Vector2> positions)
        {
            if (handles == null) throw new ArgumentNullException(nameof(handles));
            if (positions == null) throw new ArgumentNullException(nameof(positions));
            var targetLength = ShaperValues.GetTargetSegmentLength(values);
            if (IsDisposed || handles.Count > 0) return false;
            if (!values.TryGetValue(From, out var start) || !values.TryGetValue(To, out var end)) return false;
            if (!values.TryGetValue(FromSide, out var startSide) || !Location.IsFinite(startSide)) return false;
            if (!values.TryGetValue(ToSide, out var endSide) || !Location.IsFinite(endSide)) return false;

            var hinges = Source.Hinges;
            if (hinges.Count < 2) return false;
            var length = hinges[hinges.Count - 1].Distance;
            var gap = Math.Max(UniMath.Epsilon, length * LengthTolerance);
            if (!(start >= -gap) || !(end <= length + gap)) return false;

            (start, end) = (Math.Max(start, 0f), Math.Min(end, length));
            if (!(end - start > gap)) return false;
            if (!TryGetPlaces(hinges, start, end, targetLength, gap, out var places)) return false;

            var smooth = values.TryGetValue(Smooth, out var value) ? Math.Clamp(value, 0f, 1f) : 0f;
            var way = places.Select(place => GetPosition(hinges, place, gap, GetSide(place))).ToArray();
            foreach (var position in RemoveRepeated(way, Math.Max(UniMath.Epsilon, length * MergeTolerance)))
                positions.Add(position);

            return true;

            float GetSide(float place)
            {
                if (place <= start) return startSide;
                if (place >= end) return endSide;

                var rate = ((double)place - start) / ((double)end - start);
                rate += (rate * rate * (3d - 2d * rate) - rate) * smooth;
                return (float)(startSide + ((double)endSide - startSide) * rate);
            }
        }

        /// <summary>
        /// Finds a single place beside the source, as a distance along it and one to its right. A way that leads there
        /// goes through the same position.
        /// </summary>
        public bool TryGetPosition(float distance, float side, out Vector2 position)
        {
            position = default;
            var hinges = Source.Hinges;
            if (IsDisposed || hinges.Count < 2 || !Location.IsFinite(side)) return false;

            var length = hinges[hinges.Count - 1].Distance;
            var gap = Math.Max(UniMath.Epsilon, length * LengthTolerance);
            if (!(distance >= -gap) || !(distance <= length + gap)) return false;

            position = GetPosition(hinges, Math.Clamp(distance, 0f, length), gap, side);
            return true;
        }

        // Every hinge of the source counts, and a longer way between two of them is divided evenly.
        private bool TryGetPlaces(
            IReadOnlyList<Hinge<Vector2, float>> hinges,
            float start,
            float end,
            float targetLength,
            float gap,
            out List<float> places)
        {
            places = new List<float> { start };
            var marks = hinges.Select(hinge => hinge.Distance)
                .Where(distance => distance - start > gap && end - distance > gap).Append(end);

            foreach (var mark in marks)
            {
                var from = places[places.Count - 1];
                var count = Math.Max(1d, Math.Ceiling(((double)mark - from) / targetLength));
                if (count > Shaper.MaximumPositionCount - places.Count) return false;

                for (int step = 1; step < (int)count; step++)
                    places.Add((float)(from + ((double)mark - from) * step / count));
                places.Add(mark);
            }

            return true;
        }

        // On the inside of a turn several places lie at the corner. Both ends stay exactly where they are.
        private IEnumerable<Vector2> RemoveRepeated(Vector2[] way, float gap)
        {
            var (last, end) = (way[0], way[way.Length - 1]);
            yield return last;

            foreach (var position in way.Skip(1).Take(way.Length - 2))
            {
                if (UniMath.Distance(last, position) <= gap || UniMath.Distance(position, end) <= gap) continue;
                yield return last = position;
            }

            yield return end;
        }

        // It depends on nothing but the place, so that two ways that meet there have the same position. The way lies
        // straight beside its place. Toward a turn it leans over to the corner there, so that a way that moves to
        // another side does so evenly on both legs.
        private Vector2 GetPosition(IReadOnlyList<Hinge<Vector2, float>> hinges, float place, float gap, float side)
        {
            var leg = FindLeg(hinges, place + gap);
            var (from, to) = (hinges[leg], hinges[leg + 1]);
            var (start, end) = (GetRight(hinges, leg), GetRight(hinges, leg + 1));
            if (place - from.Distance <= gap) return GetBeside(from.Position, start);
            if (to.Distance - place <= gap) return GetBeside(to.Position, end);

            var along = GetDirection(hinges, leg);
            var length = (double)to.Distance - from.Distance;
            var (low, high) = (
                (start.X * along.X + start.Y * along.Y) * side, (end.X * along.X + end.Y * along.Y) * side);
            var way = (double)place - from.Distance;
            way += Lean(low, way) + Lean(high, length - way);
            way = Math.Max(low, Math.Min(length + high, way));
            return new Vector2(
                (float)(from.Position.X + along.X * way + along.Y * side),
                (float)(from.Position.Y + along.Y * way - along.X * side));

            Vector2 GetBeside(Vector2 origin, (double X, double Y) right) =>
                new((float)(origin.X + right.X * side), (float)(origin.Y + right.Y * side));

            // How far a place follows the shift of the corner that lies at a distance from it.
            double Lean(double shift, double distance)
            {
                var reach = Math.Min(length / 2d, Math.Abs(shift) * LeaningLength);
                return distance < reach ? shift * (1d - distance / reach) : 0d;
            }
        }

        // The leg that a place lies on, by the number of the hinge that it starts at.
        private int FindLeg(IReadOnlyList<Hinge<Vector2, float>> hinges, float distance)
        {
            var (low, high) = (0, hinges.Count - 2);

            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                if (hinges[middle].Distance <= distance) low = middle;
                else high = middle - 1;
            }

            return low;
        }

        private (double X, double Y) GetDirection(IReadOnlyList<Hinge<Vector2, float>> hinges, int leg)
        {
            var (from, to) = (hinges[leg].Position, hinges[leg + 1].Position);
            var length = UniMath.Distance(from, to);
            return (((double)to.X - from.X) / length, ((double)to.Y - from.Y) / length);
        }

        // The way to the right at a hinge. Inside of the segment it leads to where the right sides of both legs meet.
        private (double X, double Y) GetRight(IReadOnlyList<Hinge<Vector2, float>> hinges, int index)
        {
            var before = GetDirection(hinges, Math.Max(index - 1, 0));
            var after = GetDirection(hinges, Math.Min(index, hinges.Count - 2));
            var (x, y) = ((before.Y + after.Y) / 2d, -(before.X + after.X) / 2d);
            var length = Math.Sqrt(x * x + y * y);
            // It turns right around.
            if (length < 1e-6d) return (before.Y, -before.X);

            var reach = Math.Min(1d / length, LongestCorner) / length;
            return (x * reach, y * reach);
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
            Source.EventHub.Disconnect(this);
            _eventHub.Dispose();
        }
    }
}
