using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A Spine and the lanes beside it. Everything from the first lane to the last one is pavement, and what no lane
    /// covers in between is hatched. Lanes that leave go on in an Avenue of their own, with which they have a Node in
    /// common. A lane that lies alone is an Avenue whose Spine is the lane itself.
    /// </summary>
    public class Avenue : IDisposable
    {
        // Front --------------------
        public Spine Spine { get; }
        public IReadOnlyList<Lane> Lanes => _lanes;

        // Property
        public bool IsDisposed { get; private set; }

        // Control
        /// <summary>
        /// How far the pavement goes on behind the outer lines where no other Avenue lies beside them.
        /// </summary>
        public float Shoulder
        {
            get => _shoulder;
            set
            {
                if (!(value >= 0f) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
                if (value == _shoulder) return;
                _shoulder = value;
                Spine.Refresh();
            }
        }

        // Internal
        // The cosine of the widest turn between two lanes that go on into each other.
        private const float MeetingCosine = 0.5f;
        private readonly List<Lane> _lanes = new();
        private float _shoulder;
        // Raised once when the Avenue is disposed.
        internal event Action Ended;


        // Content --------------------
        // Construction
        /// <summary>
        /// Starts without a lane. The line has to exist longer than the Avenue, which ends together with it.
        /// </summary>
        public Avenue(IReadOnlySegment<Vector2, float> line) => Spine = new Spine(this, line);

        /// <summary>
        /// Puts lanes beside each other from one end to the other, from the left to the right, with the Spine in the
        /// middle of them. It stays there when lanes are added or removed.
        /// </summary>
        public Avenue(IReadOnlySegment<Vector2, float> line, float laneWidth, params LaneDirection[] lanes) : this(line)
        {
            if (lanes == null) throw new ArgumentNullException(nameof(lanes));

            for (int i = 0; i < lanes.Length; i++)
                AddLane(lanes[i], (i - (lanes.Length - 1) / 2f) * laneWidth, laneWidth);
        }

        // Lanes --------------------
        /// <summary>
        /// Adds a lane from one end of the Spine to the other.
        /// </summary>
        public Lane AddLane(LaneDirection direction, float side, float width)
        {
            var (from, to) = (new SpinePoint(0f, side), new SpinePoint(Spine.Length, side));
            return direction == LaneDirection.Forward ? AddLane(from, to, width) : AddLane(to, from, width);
        }

        /// <summary>
        /// Adds a lane between two new Nodes. The vehicles drive from the start to the end. With different sides the
        /// lane moves over smoothly.
        /// </summary>
        public Lane AddLane(SpinePoint start, SpinePoint end, float width)
        {
            ThrowIfDisposed();
            (start, end) = (Spine.Tidy(start), Spine.Tidy(end));
            Check(new LaneWay(start, end, width));

            return Insert(Spine.AddNode(start), Spine.AddNode(end), width);
        }

        /// <summary>
        /// Adds a lane between two Nodes. The lane goes on from others that end or start there. A Node of another
        /// Avenue has to lie at an end of the Spine.
        /// </summary>
        public Lane AddLane(Node start, Node end, float width)
        {
            ThrowIfDisposed();
            if (start == null) throw new ArgumentNullException(nameof(start));
            if (end == null) throw new ArgumentNullException(nameof(end));
            var (from, to) = (Spine.Find(start), Spine.Find(end));
            Check(new LaneWay(from, to, width));
            CheckMeeting(start, true);
            CheckMeeting(end, false);

            foreach (var (node, place) in new[] { (start, from), (end, to) })
                if (!Spine.Has(node)) Spine.SetPlace(node, place);
            return Insert(start, end, width);

            // One lane arrives at a Node and one leaves from it.
            void CheckMeeting(Node node, bool isStart)
            {
                foreach (var lane in Lane.FindAt(node))
                {
                    if (lane.Avenue == null || (isStart ? lane.Start : lane.End) == node)
                        throw new InvalidOperationException("Another lane goes on from the Node already.");
                    if (lane.Width != width)
                        throw new ArgumentException("Lanes that go on into each other have the same width.");
                    var place = lane.Avenue.Spine.GetPlace(node);
                    if (lane.Avenue != this) lane.Avenue.CheckLeaving(lane, place);

                    var driving = Spine.GetDirection(Spine.Find(node).Along) * (from.Along < to.Along ? 1f : -1f);
                    var other = lane.Avenue.Spine.GetDirection(place.Along)
                        * (lane.Avenue.GetDirection(lane) == LaneDirection.Forward ? 1f : -1f);
                    if (Vector2.Dot(driving, other) < MeetingCosine)
                        throw new ArgumentException("The lanes do not go on into the same direction.");
                }
            }
        }

        private Lane Insert(Node start, Node end, float width)
        {
            var entry = Spine.CreateEntry(Spine.GetPlace(start), Spine.GetPlace(end));
            var lane = new Lane(this, start, end, width, entry);
            _lanes.Add(lane);
            Refresh();

            return lane;
        }

        /// <summary>
        /// Goes on with a lane of another Avenue from one end of the Spine to the other. The line starts where that
        /// lane ends, or ends where it starts, either at the lane or beside it. So lanes that leave together also lie
        /// together here.
        /// </summary>
        public Lane Continue(Lane lane)
        {
            ThrowIfDisposed();
            if (lane == null) throw new ArgumentNullException(nameof(lane));
            if (lane.IsRemoved || lane.Avenue == null || lane.Avenue == this)
                throw new ArgumentException("The lane has to be one of another Avenue.", nameof(lane));

            foreach (var (node, isStart) in new[] { (lane.End, true), (lane.Start, false) })
            {
                if (Lane.FindAt(node).Count() > 1 || !TryFind(node, out var place)) continue;
                var avenue = lane.Avenue;
                var direction = avenue.Spine.GetDirection(avenue.Spine.GetPlace(node).Along);
                var driving = Vector2.Dot(Spine.GetDirection(place.Along), direction) > 0f
                    == (avenue.GetDirection(lane) == LaneDirection.Forward);
                // The vehicles drive to the other end from here, or arrive from there.
                if ((place.Along == 0f) != (driving == isStart)) continue;

                var other = Spine.AddNode((place.Along == 0f ? Spine.Length : 0f, place.Side));
                try { return isStart ? AddLane(node, other, lane.Width) : AddLane(other, node, lane.Width); }
                catch
                {
                    Spine.Release(other);
                    throw;
                }
            }

            throw new ArgumentException("The Spine does not start or end at a free end of the lane.", nameof(lane));

            bool TryFind(Node node, out SpinePoint place)
            {
                place = default;
                try { place = Spine.Find(node); }
                catch (ArgumentException) { return false; }
                return true;
            }
        }

        /// <summary>
        /// Divides a lane at a distance along the Spine. The lane ends there now, and the returned one goes on from it.
        /// To take a stretch out of a lane, divide it twice and remove the middle.
        /// </summary>
        public Lane Split(Lane lane, float along)
        {
            CheckOwn(lane);
            var way = GetWay(lane);
            if (!(along >= way.From.Along + Spine.MinGap && along <= way.To.Along - Spine.MinGap))
                throw new ArgumentOutOfRangeException(nameof(along), along, "The lane is not there.");
            if (way.IsMovingOver) throw new InvalidOperationException("The lane moves over to another side.");

            var (node, end) = (Spine.AddNode((along, way.From.Side)), lane.End);
            lane.EndAt(node);
            WritePlaces();

            return Insert(node, end, lane.Width);
        }

        /// <summary>
        /// Removes a lane, together with the lanes of a Junction that go on from it.
        /// </summary>
        public void RemoveLane(Lane lane)
        {
            CheckOwn(lane);
            Drop(lane);
        }

        internal void Drop(Lane lane)
        {
            var neighbors = FindNeighbors();
            Remove(lane);
            Refresh(neighbors);
        }

        private void Remove(Lane lane)
        {
            var (start, end) = (lane.Start, lane.End);
            foreach (var link in lane.Next.Concat(lane.Previous).Where(link => link.Junction != null))
                link.Junction.RemoveLane(link);
            _lanes.Remove(lane);
            lane.Dispose();

            foreach (var node in new[] { start, end }.Where(node => node != null))
                if (!_lanes.Any(other => other.Start == node || other.End == node)) Spine.Release(node);
        }

        /// <summary>
        /// Moves a Node to another place in the Avenue, together with all lanes that start or end there.
        /// </summary>
        public void MoveNode(Node node, SpinePoint place)
        {
            ThrowIfDisposed();
            var before = Spine.GetPlace(node);
            if (!Spine.Owns(node))
                throw new ArgumentException("Another Avenue keeps the Node in its place.", nameof(node));
            place = Spine.Tidy(place);

            Spine.SetPlace(node, place);
            try { CheckAll(); }
            catch
            {
                Spine.SetPlace(node, before);
                throw;
            }

            WritePlaces();
            CheckLinks();
            Refresh();
        }

        // Puts another Node in the place of one, at which some lanes start or end. So they go on into those of another
        // Avenue, or do not any more.
        internal void Exchange(Node node, Node other)
        {
            var neighbors = FindNeighbors();
            if (!Spine.Has(other)) Spine.SetPlace(other, Spine.GetPlace(node));
            foreach (var lane in _lanes)
            {
                if (lane.Start == node) lane.Exchange(ConnectionSide.From, other);
                if (lane.End == node) lane.Exchange(ConnectionSide.To, other);
            }

            Spine.Release(node);
            Refresh(neighbors);
        }

        // Checks --------------------
        private void Check(LaneWay way, Lane self = null)
        {
            if (!(way.Width > 0f) || float.IsInfinity(way.Width))
                throw new ArgumentOutOfRangeException(nameof(way.Width), way.Width, "A lane has a width.");
            if (!(way.To.Along - way.From.Along >= Spine.MinGap))
                throw new ArgumentException($"A lane is at least {Spine.MinGap} long.");
            if (_lanes.Any(lane => lane != self && GetWay(lane).Overlaps(way)))
                throw new InvalidOperationException("Two lanes would overlap.");
            foreach (var lane in _lanes)
                foreach (var node in new[] { lane.Start, lane.End })
                    if (GoesOn(lane, node)) CheckLeaving(lane, Spine.GetPlace(node), way);
        }

        private void CheckAll()
        {
            foreach (var lane in _lanes) Check(GetWay(lane), lane);
        }

        // A lane that goes on beside the Avenue has nothing in its way.
        private void CheckLeaving(Lane lane, SpinePoint place, LaneWay? added = null)
        {
            var sides = _lanes.Where(other => other != lane).Select(GetWay)
                .Concat(added is { } way ? new[] { way } : Array.Empty<LaneWay>())
                .Where(other => other.From.Along < place.Along && place.Along < other.To.Along)
                .Select(other => other.GetSide(place.Along)).ToArray();
            if (sides.Any(side => side < place.Side) && sides.Any(side => side > place.Side))
                throw new InvalidOperationException("A lane between others cannot leave the Avenue.");
        }

        // A lane of a Junction goes on from an end of the Spine.
        private void CheckLinks()
        {
            foreach (var lane in _lanes)
                foreach (var node in new[] { lane.Start, lane.End })
                {
                    var along = Spine.GetPlace(node).Along;
                    if (along == 0f || along == Spine.Length) continue;
                    foreach (var link in Lane.FindAt(node).Where(link => link.Junction != null).ToArray())
                        link.Junction.RemoveLane(link);
                }
        }

        private void CheckOwn(Lane lane)
        {
            ThrowIfDisposed();
            if (lane == null) throw new ArgumentNullException(nameof(lane));
            if (lane.Avenue != this || lane.IsRemoved)
                throw new ArgumentException("The lane is not one of the Avenue.", nameof(lane));
        }

        // Places --------------------
        /// <summary>
        /// Which way the vehicles of a lane drive along the Spine.
        /// </summary>
        public LaneDirection GetDirection(Lane lane)
        {
            CheckOwn(lane);
            return Spine.GetPlace(lane.Start).Along < Spine.GetPlace(lane.End).Along
                ? LaneDirection.Forward : LaneDirection.Backward;
        }

        /// <summary>
        /// An end of the Avenue, to put it to a Junction.
        /// </summary>
        public AvenueEnd GetEnd(SpineSide side) => new(this, side);

        internal LaneWay GetWay(Lane lane) =>
            new(Spine.GetPlace(lane.Start), Spine.GetPlace(lane.End), lane.Width);

        // Neighbors --------------------
        // Whether the lane goes on into one of another Avenue, or comes from there.
        internal bool GoesOn(Lane lane, Node node) =>
            Lane.FindAt(node).Any(other => other.Avenue != null && other.Avenue != this);

        // The Avenues that have a Node in common with this one.
        private Avenue[] FindNeighbors() => FindBeside(Spine.Nodes);

        // Those of them that start or end where this Spine says.
        internal Avenue[] FindFollowers() => FindBeside(Spine.Nodes.Where(Spine.Owns));

        private Avenue[] FindBeside(IEnumerable<Node> nodes) => nodes.SelectMany(Lane.FindAt)
            .Select(lane => lane.Avenue).Where(avenue => avenue != null && avenue != this).Distinct().ToArray();

        // Updates --------------------
        // The Spine has other places for the Nodes.
        internal void WritePlaces()
        {
            foreach (var lane in _lanes)
                LaneShaper.Write(lane.Path.ShaperEntry, Spine.GetPlace(lane.Start), Spine.GetPlace(lane.End));
        }

        private void Refresh(params Avenue[] others)
        {
            Spine.Refresh();
            foreach (var avenue in FindNeighbors().Union(others)) avenue.Spine.Refresh();
        }

        // Lifetime --------------------
        internal void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Avenue));
        }

        /// <summary>
        /// Ends the Avenue with its lanes. The line stays, and so do other Avenues that went on from here.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            var neighbors = FindNeighbors();
            foreach (var lane in _lanes.ToArray()) Remove(lane);
            Spine.Dispose();
            foreach (var avenue in neighbors) avenue.Spine.Refresh();
            Ended?.Invoke();
        }
    }
}
