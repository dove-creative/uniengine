using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.LineCraft
{
    // Where a point of a line is. The direction on a bend is halfway between both legs.
    internal readonly struct Place : IEquatable<Place>
    {
        // Front
        public Vector3 Position { get; }
        public Vector3 Direction { get; }
        public float Distance { get; }
        // Whether the line turns here at all, also in the middle of a curve.
        public bool IsBend { get; }
        // Whether it turns at a Node.
        public bool IsCorner { get; }


        // Content
        public Place(Vector3 position, Vector3 direction, float distance, bool isBend, bool isCorner) =>
            (Position, Direction, Distance, IsBend, IsCorner) = (position, direction, distance, isBend, isCorner);

        public Place MoveTo(Vector3 position, float distance) => new(position, Direction, distance, IsBend, IsCorner);

        public bool Equals(Place other) =>
            Position == other.Position
            && Direction == other.Direction
            && Distance == other.Distance
            && IsBend == other.IsBend
            && IsCorner == other.IsCorner;

        public override bool Equals(object obj) => obj is Place other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Position, Direction, Distance, IsBend, IsCorner);
    }

    // The way a line takes: straight legs with a stop at both ends and at each bend. It has no stops as long as it has
    // no length or is not made of connected segments. The X and Y of a planar segment become X and Z.
    internal class LinePath
    {
        // Front
        public static LinePath Empty { get; } = new();
        public IReadOnlyList<Place> Stops { get; private set; } = Array.Empty<Place>();
        public bool IsEmpty => Stops.Count == 0;
        public float Length => IsEmpty ? 0f : Stops[Stops.Count - 1].Distance;
        // Where the top of the line is, which the turn around it depends on.
        public Vector3 Up { get; private set; } = Vector3.UnitY;

        // Internal
        public const float MinGap = 0.0001f;
        private const float StraightSine = 0.001f;
        // The Node at each stop, if there is one, and then those that the path goes straight through.
        private object[] _nodes = Array.Empty<object>();
        private Vector3[] _directions = Array.Empty<Vector3>();
        // Every segment and route that the path goes along, and which part of the way it is.
        private (IReadOnlySegment Source, bool IsForward, float From, float To)[] _legs = { };


        // Content --------------------
        // Construction
        private LinePath() { }
        public LinePath(IReadOnlySegment segment)
        {
            var line = new List<(Vector3 Position, object Node)>();
            var legs = new List<(IReadOnlySegment Source, bool IsForward, int From, int To)>();
            var isConnected = TryAddLine(segment, true, line, legs);
            var ways = GetDistances(line);
            var passed = RemoveStraightPoints(line);
            if (!isConnected || line.Count < 2) return;

            _nodes = line.Select(each => each.Node).Concat(passed).ToArray();
            _directions = Enumerable.Range(1, line.Count - 1)
                .Select(i => Vector3.Normalize(line[i].Position - line[i - 1].Position)).ToArray();

            _legs = legs.Select(leg => (leg.Source, leg.IsForward, ways[leg.From], ways[leg.To])).ToArray();
            var distances = GetDistances(line);
            Stops = line.Select((each, i) =>
            {
                var isBend = i > 0 && i < line.Count - 1;
                return new Place(each.Position, GetDirection(i), distances[i], isBend, isBend && each.Node != null);
            }).ToArray();
        }

        private static float[] GetDistances(IReadOnlyList<(Vector3 Position, object Node)> line)
        {
            var distances = new float[line.Count];
            for (int i = 1; i < line.Count; i++)
                distances[i] = distances[i - 1] + Vector3.Distance(line[i - 1].Position, line[i].Position);

            return distances;
        }

        // Nodes are asked directly, because a Node that moves tells its segments one after another.
        private bool TryAddLine(
            IReadOnlySegment segment,
            bool isForward,
            List<(Vector3 Position, object Node)> line,
            List<(IReadOnlySegment Source, bool IsForward, int From, int To)> legs)
        {
            // It goes on from the last stop, or makes the first one.
            var lastStop = Math.Max(line.Count - 1, 0);
            if (segment is IRoute route)
            {
                var views = isForward ? route.Views : route.Views.Reverse();
                if (route.Views.Count == 0
                    || !views.All(view => TryAddLine(view.Source, view.IsForward == isForward, line, legs)))
                    return false;

                legs.Add((segment, isForward, lastStop, line.Count - 1));
                return true;
            }

            if (!TryGetPosition(segment.From, out var from) || !TryGetPosition(segment.To, out var to)) return false;
            var isStraight = segment is Segment<Vector3, Quaternion> { ShaperEntry: null }
                or Segment<Vector2, float> { ShaperEntry: null };
            var positions = isStraight ? new[] { from, to } : ReadHinges(segment);
            if (positions.Length < 2) return false;

            var (start, end) = isForward ? (segment.From, segment.To) : (segment.To, segment.From);
            if (!isForward) (from, to) = (to, from);
            if (line.Count == 0) line.Add((from, start));
            if (Vector3.Distance(line[line.Count - 1].Position, from) > MinGap) return false;

            if (line.Count == 1 && segment is GeoSystem.Geometry.Solid.Segment first) Up = first.Up;
            var between = positions.Skip(1).Take(positions.Length - 2);
            foreach (var position in isForward ? between : between.Reverse()) Add(position, null);
            Add(to, end);
            legs.Add((segment, isForward, lastStop, line.Count - 1));

            return true;

            void Add(Vector3 position, object node)
            {
                var last = line[line.Count - 1];
                if (Vector3.Distance(last.Position, position) > MinGap) line.Add((position, node));
                else if (last.Node == null) line[line.Count - 1] = (last.Position, node);
            }
        }

        private static bool TryGetPosition(object node, out Vector3 position)
        {
            position = node switch
            {
                IPositioned<Vector3> spatial => spatial.Position,
                IPositioned<Vector2> planar => ToSpace(planar.Position),
                _ => default,
            };

            return node is IPositioned<Vector3> or IPositioned<Vector2>;
        }

        private static Vector3[] ReadHinges(IReadOnlySegment segment) => segment switch
        {
            IReadOnlySegment<Vector3, Quaternion> spatial => spatial.Hinges.Select(hinge => hinge.Position).ToArray(),
            IReadOnlySegment<Vector2, float> planar =>
                planar.Hinges.Select(hinge => ToSpace(hinge.Position)).ToArray(),
            _ => Array.Empty<Vector3>(),
        };

        // What lies to the right on the plane also does so when it is seen from above.
        private static Vector3 ToSpace(Vector2 position) => new(position.X, 0f, position.Y);

        private List<object> RemoveStraightPoints(List<(Vector3 Position, object Node)> line)
        {
            var passed = new List<object>();

            for (int i = line.Count - 2; i > 0; i--)
            {
                var before = Vector3.Normalize(line[i].Position - line[i - 1].Position);
                var after = Vector3.Normalize(line[i + 1].Position - line[i].Position);
                if (Vector3.Cross(before, after).Length() >= StraightSine || Vector3.Dot(before, after) <= 0f) continue;

                if (line[i].Node != null) passed.Add(line[i].Node);
                line.RemoveAt(i);
            }

            return passed;
        }

        private Vector3 GetDirection(int stop)
        {
            var before = _directions[Math.Max(stop - 1, 0)];
            var after = _directions[Math.Min(stop, _directions.Length - 1)];
            var middle = before + after;

            return middle.LengthSquared() > 1e-8f ? Vector3.Normalize(middle) : after;
        }

        /// <summary>
        /// The same path beside this one.
        /// </summary>
        public LinePath MoveTo(Vector3 start, Vector3 up)
        {
            var offset = start - Stops[0].Position;
            return new LinePath
            {
                Stops = Stops.Select(stop => stop.MoveTo(stop.Position + offset, stop.Distance)).ToArray(),
                Up = up,
                _nodes = _nodes,
                _directions = _directions,
            };
        }

        /// <summary>
        /// The piece between two distances, with the same turn around the path. It is empty when the second one does not
        /// lie behind the first.
        /// </summary>
        public LinePath Cut(float from, float to)
        {
            if (!TryGetPlace(from, out var start) || !TryGetPlace(to, out var end)) return Empty;
            if (end.Distance - start.Distance <= MinGap) return Empty;

            var first = Enumerable.Range(0, _directions.Length).Last(i => Stops[i].Distance <= start.Distance);
            var last = Enumerable.Range(0, _directions.Length).Last(i => Stops[i].Distance < end.Distance);
            var inner = Enumerable.Range(first + 1, last - first).ToArray();

            return new LinePath
            {
                Stops = inner
                    .Select(i => Stops[i].MoveTo(Stops[i].Position, Stops[i].Distance - start.Distance))
                    .Prepend(new Place(start.Position, _directions[first], 0f, false, false))
                    .Append(new Place(end.Position, _directions[last], end.Distance - start.Distance, false, false))
                    .ToArray(),
                Up = GetFrames()[first].Y,
                // The ends are somewhere between the Nodes.
                _nodes = inner.Select(i => _nodes[i]).Prepend(null).Append(null).Concat(_nodes).ToArray(),
                _directions = _directions.Skip(first).Take(last - first + 1).ToArray(),
            };
        }

        // Query
        // Null for a bend in the middle of a segment.
        public object GetNode(int stop) => _nodes[stop];
        public bool HasNode(object node) => Array.IndexOf(_nodes, node) >= 0;

        // How far along the path a pin is. NaN when it is somewhere else, or beyond an end of what it is pinned to.
        public float GetDistance(ISegmentPin pin)
        {
            foreach (var (source, isForward, from, to) in _legs)
            {
                if (source != pin.AnchorSegment) continue;

                var distance = pin.Location.ToDistance(to - from);
                if (distance < -MinGap || distance > to - from + MinGap) return float.NaN;
                return isForward ? from + distance : to - distance;
            }

            return float.NaN;
        }

        // What is very near to a stop is at the stop.
        public bool TryGetPlace(float distance, out Place place)
        {
            var isInside = !IsEmpty && distance >= -MinGap && distance <= Length + MinGap;
            place = isInside ? GetPlace(distance) : default;

            return isInside;
        }

        private Place GetPlace(float distance)
        {
            foreach (var stop in Stops)
                if (Math.Abs(stop.Distance - distance) <= MinGap) return stop;

            var leg = 0;
            while (Stops[leg + 1].Distance < distance) leg++;
            var (from, to) = (Stops[leg], Stops[leg + 1]);
            var rate = (distance - from.Distance) / (to.Distance - from.Distance);

            return new Place(Vector3.Lerp(from.Position, to.Position, rate), _directions[leg], distance, false, false);
        }

        // How a section lies on each leg of a bar that follows the path.
        public Frame[] GetFrames()
        {
            var frames = new Frame[_directions.Length];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = i == 0
                    ? Frame.Upright(_directions[0], Up)
                    : new Bend(frames[i - 1], _directions[i]).After;

            return frames;
        }

        // Where a point of a section lies at a place of the path, and how something stands there whose X and Y are those
        // of the section. On a bend it looks halfway between both legs.
        public (Vector3 Position, Quaternion Rotation) GetPose(Place place, Vector2 at)
        {
            var frames = GetFrames();

            if (place.IsBend)
            {
                var stop = Enumerable.Range(1, frames.Length - 1).First(i => Stops[i].Distance == place.Distance);
                var bend = new Bend(frames[stop - 1], _directions[stop]);
                return (place.Position + bend.ToTip(at), bend.GetMiddle(place.Direction).ToRotation());
            }

            var leg = Enumerable.Range(0, frames.Length).Last(i => i == 0 || Stops[i].Distance <= place.Distance);
            var frame = frames[leg];
            return (place.Position + frame.To(at), frame.ToRotation());
        }
    }
}
