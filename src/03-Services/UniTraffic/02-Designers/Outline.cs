using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // One side of the area of an Avenue, where its white line lies. Behind it there is a shoulder, unless another
    // Avenue lies there.
    internal class Outline
    {
        // Front --------------------
        public AvenueShape Shape { get; }
        public bool IsLeft { get; }
        public float Length => _stops[_stops.Count - 1].Way;
        public IReadOnlyList<Stop> Stops => _stops;
        // From the smallest to the largest coordinates.
        public (Vector2 Min, Vector2 Max) Box { get; }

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
        // Where another Avenue lies beside it, in the order of the outline.
        private readonly List<(float From, float To, Contact Contact)> _contacts = new();
        private Avenue Avenue => Shape.Avenue;
        // To the inside, half of the line that is painted there.
        private float PaintMiddle => (IsLeft ? 1f : -1f) * DesignLine.DefaultWidth / 2f;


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

        // Whether the Avenue ends there and does not go on into another one.
        public bool IsAtEnd(float way)
        {
            var isStart = way <= WayTolerance;
            if (!isStart && way < Length - WayTolerance) return false;
            var along = _stops[isStart ? 0 : _stops.Count - 1].Place.Along;
            return along == 0f ? Shape.IsOpen(SpineSide.Start)
                : along == Avenue.Spine.Length && Shape.IsOpen(SpineSide.End);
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

        // Contacts --------------------
        // What the joints with other Avenues have found.
        public void SetContacts(IEnumerable<Contact> contacts)
        {
            _contacts.Clear();
            _contacts.AddRange(contacts.Where(contact => contact.Has(this)).Select(contact =>
            {
                var way = contact.GetWay(this);
                return (way[0].Foot.Way, way[way.Count - 1].Foot.Way, contact);
            }).OrderBy(each => each.Item1));
        }

        // What lies beside an end of the outline.
        public Contact GetContact(bool isStart) => _contacts.Where(each =>
            isStart ? each.From <= WayTolerance : each.To >= Length - WayTolerance)
            .Select(each => each.Contact).FirstOrDefault();

        // The contacts, and what is free between them.
        private IEnumerable<(float From, float To, Contact Contact)> GetParts()
        {
            var place = 0f;

            foreach (var (from, to, contact) in _contacts)
            {
                if (to - place <= WayTolerance) continue;
                if (from - place > WayTolerance) yield return (place, from, null);
                yield return (Math.Max(from, place), to, contact);
                place = to;
            }

            if (Length - place > WayTolerance) yield return (place, Length, null);
        }

        // Lines --------------------
        // Where the Avenue is attached to another one, both have a line in common that comes from the contact.
        public IEnumerable<DesignLine> CreateLines()
        {
            (RoadMaterial? Material, float From, float To) last = default;

            foreach (var (from, to, contact) in GetParts())
            {
                var material = contact == null ? RoadMaterial.White : contact.SideMaterial;

                if (material == last.Material)
                {
                    last.To = to;
                    continue;
                }

                if (last.Material is { } done) yield return CreateLine(done, last.From, last.To);
                last = (material, from, to);
            }

            if (last.Material is { } rest) yield return CreateLine(rest, last.From, last.To);
        }

        private DesignLine CreateLine(RoadMaterial material, float from, float to) =>
            new(material, GetStops(from, to).Select(stop => stop.Point), PaintMiddle);

        // Shoulders --------------------
        public IEnumerable<DesignFace> CreateShoulders()
        {
            if (Avenue.Shoulder == 0f) yield break;

            foreach (var (from, to, contact) in GetParts())
            {
                if (contact == null) yield return CreateShoulder(GetFreeStops(from, to).Select(stop =>
                    (stop.Position, stop.Way == from || stop.Way == to ? GetEdge(stop) : GetFreeEdge(stop))));
                else if (contact.HasShoulders) yield return CreateShoulder(contact.GetWay(this)
                    .Select(each => (each.Foot.Position, GetEdge(each.Foot.Position, each.Other.Position))));
            }
        }

        // Next to a contact the shoulder can start at an angle. It has its whole width again not much later.
        private IEnumerable<Stop> GetFreeStops(float from, float to)
        {
            var stops = GetStops(from, to).ToList();
            foreach (var way in new[] { from + Avenue.Shoulder, to - Avenue.Shoulder })
            {
                if (way == Avenue.Shoulder || way == Length - Avenue.Shoulder) continue;
                if (stops.All(stop => Math.Abs(stop.Way - way) > WayTolerance) && way > from && way < to)
                    stops.Insert(stops.FindIndex(stop => stop.Way > way), GetStop(FindLeg(way), way));
            }

            return stops;
        }

        private DesignFace CreateShoulder(IEnumerable<(Vector2 Line, Vector2 Edge)> places)
        {
            var ways = places.ToArray();
            var (lines, edges) = (ways.Select(each => each.Line), ways.Select(each => each.Edge));
            return DesignFace.CreatePavement(IsLeft ? edges : lines, IsLeft ? lines : edges);
        }

        private Vector2 GetFreeEdge(Stop stop) => Shape.GetPosition(
            (stop.Place.Along, stop.Place.Side + (IsLeft ? -Avenue.Shoulder : Avenue.Shoulder)));

        // Two shoulders share what lies between their Avenues.
        private Vector2 GetEdge(Vector2 position, Vector2 other)
        {
            var gap = Vector2.Distance(position, other);
            return gap <= Contact.AttachedGap
                ? position
                : position + (other - position) / gap * Math.Min(Avenue.Shoulder, gap / 2f);
        }

        // Next to another Avenue the shoulder starts along the way to it.
        private Vector2 GetEdge(Stop stop)
        {
            foreach (var (from, to, contact) in _contacts)
            {
                var isFrom = Math.Abs(from - stop.Way) <= WayTolerance;
                if (!isFrom && Math.Abs(to - stop.Way) > WayTolerance) continue;

                var way = contact.GetWay(this);
                var (foot, other) = isFrom ? way[0] : way[way.Count - 1];
                if (Vector2.Distance(foot.Position, other.Position) > Contact.AttachedGap)
                    return GetEdge(foot.Position, other.Position);
            }

            return GetFreeEdge(stop);
        }

        // Where the pavement ends beside an end of the outline.
        public Vector2 GetEdgeAt(bool isStart)
        {
            var stop = _stops[isStart ? 0 : _stops.Count - 1];
            return GetContact(isStart) is { HasShoulders: false } || Avenue.Shoulder == 0f
                ? stop.Position
                : GetEdge(stop);
        }
    }
}
