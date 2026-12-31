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
    /// covers in between is hatched. At an end the lanes can go on into another Avenue, with which they have a Node in
    /// common, and everywhere else they leave through a Junction. A lane that lies alone is an Avenue whose Spine is the
    /// lane itself.
    /// </summary>
    public class Avenue : IDisposable
    {
        // Front --------------------
        public Spine Spine { get; }
        public IReadOnlyList<Lane> Lanes => _lanes;
        /// <summary>
        /// Where a Junction has a part of some lanes. A lane with an Opening is two of the Lanes.
        /// </summary>
        public IReadOnlyList<Opening> Openings => _openings;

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
        private readonly List<Opening> _openings = new();
        // The lanes as they would be without any Opening, each as its parts in the order in which vehicles drive on them.
        internal IReadOnlyList<IReadOnlyList<Lane>> Rows
        {
            get
            {
                if (_openings.Count == 0) return _lanes.Select(lane => new[] { lane }).ToArray();
                var next = _openings.SelectMany(opening => opening.Lanes)
                    .Where(pair => pair.Before != null && pair.Behind != null)
                    .ToDictionary(pair => pair.Before, pair => pair.Behind);
                return _lanes.Except(next.Values).Select(lane =>
                {
                    var row = new List<Lane> { lane };
                    while (next.TryGetValue(row[^1], out var behind)) row.Add(behind);
                    return row;
                }).ToArray();
            }
        }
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
        /// Avenue has to lie at an end of both Spines.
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
                    if (lane.Avenue != this && place.Along != 0f && place.Along != lane.Avenue.Spine.Length)
                        throw new InvalidOperationException(
                            "A lane that ends within its Avenue only goes on through a Junction.");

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
        /// Goes on with a lane of another Avenue from one end of the Spine to the other. That one ends or starts there
        /// together with the lane, and this one goes on with all of it or with some lanes. To leave an Avenue before its
        /// end, lanes need an Opening and a Junction.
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

        // Openings --------------------
        /// <summary>
        /// Takes a part out of some lanes for a Junction. They lie beside each other and reach to one side of the
        /// Avenue, so that others can come to them from there. The Junction has to connect both sides of each lane.
        /// </summary>
        public Opening Open(float from, float to, params Lane[] lanes)
        {
            ThrowIfDisposed();
            if (lanes == null) throw new ArgumentNullException(nameof(lanes));
            foreach (var lane in lanes) CheckOwn(lane);
            var ways = lanes.Select(GetWay).ToArray();
            if (!(to - from >= Spine.MinGap) || ways.Length == 0 || ways.Any(way => way.IsMovingOver
                || from < way.From.Along + Spine.MinGap || to > way.To.Along - Spine.MinGap))
                throw new ArgumentOutOfRangeException(nameof(from), from, "The lanes are not there, or move over.");
            var others = _lanes.Except(lanes).Select(GetWay)
                .Where(way => way.From.Along < to && way.To.Along > from).ToArray();
            if (!others.All(way => ways.All(own => way.GetSide(from) < own.From.Side)) && !others.All(way => ways.All(own => way.GetSide(from) > own.From.Side)))
                throw new ArgumentException("The lanes do not reach to one side of the Avenue.", nameof(lanes));

            var gaps = lanes.OrderBy(lane => GetWay(lane).From.Side).Select(lane =>
            {
                var isForward = GetDirection(lane) == LaneDirection.Forward;
                var middle = Split(lane, isForward ? from : to);
                Split(middle, isForward ? to : from);
                var gap = new Opening.Gap(middle.Start, middle.End);
                RemoveLane(middle);
                return gap;
            }).ToArray();
            var opening = new Opening(this, from, to, gaps);
            _openings.Add(opening);
            // Whichever was opened first, those behind stand at the end in the order of the lanes that they belong to.
            var rows = Rows;
            _lanes.Clear();
            _lanes.AddRange(rows.Select(row => row[0]).Concat(rows.SelectMany(row => row.Skip(1))));

            return opening;
        }

        /// <summary>
        /// Lets a Junction go on from some lanes that end or start at the same place between both ends of the Avenue.
        /// They lie beside each other, and nothing lies outside of them there. So lanes leave the Avenue or come to it.
        /// </summary>
        public Opening Open(SpineSide side, params Lane[] lanes)
        {
            ThrowIfDisposed();
            if (lanes == null) throw new ArgumentNullException(nameof(lanes));
            foreach (var lane in lanes) CheckOwn(lane);
            var ends = lanes.Select(GetWay).Select(way => side == SpineSide.End ? way.To : way.From).ToArray();
            var along = ends.Select(end => end.Along).DefaultIfEmpty().First();
            if (along == 0f || along == Spine.Length || ends.Any(end => end.Along != along))
                throw new ArgumentException("The lanes do not end at one place within the Avenue.", nameof(lanes));
            var nodes = lanes.Select(lane => GetDirection(lane) == LaneDirection.Forward == (side == SpineSide.End)
                ? lane.End : lane.Start).ToArray();
            if (nodes.Any(node => FindOpening(node) != null || Lane.FindAt(node).Count() > 1))
                throw new InvalidOperationException("One of the lanes goes on already.");
            // Those that go on beside them, and those that end there as well.
            var others = _lanes.Except(lanes).Select(GetWay)
                .Where(way => way.From.Along <= along && along <= way.To.Along).ToArray();
            if (!others.All(way => ends.All(end => way.GetSide(along) < end.Side)) && !others.All(way => ends.All(end => way.GetSide(along) > end.Side)))
                throw new InvalidOperationException("A lane between others cannot leave the Avenue.");

            var gaps = lanes.Zip(nodes, (lane, node) => (Lane: lane, Node: node)).OrderBy(each => Spine.GetPlace(each.Node).Side)
                .Select(each => each.Lane.End == each.Node
                    ? new Opening.Gap(each.Node, null) : new Opening.Gap(null, each.Node)).ToArray();
            var opening = new Opening(this, along, along, gaps, side);
            _openings.Add(opening);
            Refresh();

            return opening;
        }

        /// <summary>
        /// Takes an Opening back, with the lanes of the Junction there. The lanes go on as one again.
        /// </summary>
        public void Close(Opening opening)
        {
            if (opening == null) throw new ArgumentNullException(nameof(opening));
            if (!_openings.Contains(opening))
                throw new ArgumentException("The Opening is not one of the Avenue.", nameof(opening));

            var pairs = opening.Lanes;
            _openings.Remove(opening);
            foreach (var link in opening.Nodes.SelectMany(Lane.FindAt).Where(lane => lane.Junction != null).Distinct()
                .ToArray()) link.Junction.RemoveLane(link);
            foreach (var (before, behind) in pairs.Where(pair => pair.Before != null && pair.Behind != null))
            {
                var (end, start) = (before.End, behind.Start);
                before.EndAt(behind.End);
                // What goes on from its other end stays there.
                _lanes.Remove(behind);
                behind.Dispose();
                foreach (var node in new[] { end, start }) Spine.Release(node);
            }

            opening.Dispose();
            // It can have been in the way of a shorter line.
            Spine.Fit();
            WritePlaces();
            Refresh();
        }

        // To where they lie on the Spine now. They do not change their order.
        internal void Place(IEnumerable<(Opening Opening, float From, float To)> places)
        {
            var isChanged = false;
            foreach (var (opening, from, to) in places)
            {
                if (opening.From == from && opening.To == to) continue;
                foreach (var node in opening.Nodes.Where(Spine.Has))
                {
                    var (along, side) = Spine.GetPlace(node);
                    Spine.SetPlace(node, new SpinePoint(along == opening.From ? from : to, side));
                }
                opening.Move(from, to);
                isChanged = true;
            }

            if (!isChanged && Spine.IsFit) return;
            Spine.Fit();
            WritePlaces();
            Refresh();
        }

        // Whether all lanes that go on beside an Opening lie on the left of it, or false when they lie on the right. Null
        // without any. Another one can also be meant.
        internal bool? FindOutside(Opening opening, LaneWay? added = null)
        {
            var own = opening.Nodes.Where(Spine.Has).Select(node => Spine.GetPlace(node).Side).ToArray();
            var sides = _lanes.Except(opening.Lanes.SelectMany(pair => new[] { pair.Before, pair.Behind })).Select(GetWay)
                .Concat(added is { } way ? new[] { way } : Array.Empty<LaneWay>())
                .Where(way => way.From.Along < opening.To && opening.From < way.To.Along
                    || way.From.Along < opening.From && opening.From < way.To.Along)
                .Select(way => way.GetSide(opening.From)).ToArray();
            var (left, right) = (sides.Any(side => own.All(each => side < each)),
                sides.Any(side => own.All(each => side > each)));
            if (left && right) throw new InvalidOperationException("Lanes at an Opening lie outside of all others.");
            return left ? true : right ? false : (bool?)null;
        }

        internal Opening FindOpening(Node node) => _openings.Find(opening => opening.Nodes.Contains(node));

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
            foreach (var opening in _openings.Where(opening => opening.Lanes.Count == 0).ToArray())
            {
                _openings.Remove(opening);
                opening.Dispose();
            }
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
            if (FindOpening(node) != null)
                throw new InvalidOperationException("The Node lies at an Opening. Close that one before.");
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
            foreach (var opening in _openings) FindOutside(opening, way);
        }

        private void CheckAll()
        {
            foreach (var lane in _lanes) Check(GetWay(lane), lane);
        }

        // A lane of a Junction goes on from an end of the Spine.
        private void CheckLinks()
        {
            foreach (var lane in _lanes)
                foreach (var node in new[] { lane.Start, lane.End })
                {
                    var along = Spine.GetPlace(node).Along;
                    if (along == 0f || along == Spine.Length || FindOpening(node) != null) continue;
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
            foreach (var gap in _openings.SelectMany(opening => opening.Gaps))
                foreach (var lane in Lane.FindAt(gap.End)
                    .Where(lane => lane.Junction != null && gap.Start != null && lane.End == gap.Start))
                    LaneShaper.Write(lane.Path.ShaperEntry, Spine.GetPlace(gap.End), Spine.GetPlace(gap.Start));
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
            foreach (var opening in _openings) opening.Dispose();
            _openings.Clear();
            Spine.Dispose();
            foreach (var avenue in neighbors) avenue.Spine.Refresh();
            Ended?.Invoke();
        }
    }
}
