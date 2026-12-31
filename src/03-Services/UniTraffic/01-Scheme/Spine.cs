using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// The line of an Avenue. No vehicle drives along it: it has the places of all Nodes in the Avenue, as if it were
    /// straight, and gives them and the lanes between them their shape. When the line moves, they follow at once.
    /// </summary>
    public class Spine
    {
        // Front --------------------
        public Avenue Avenue { get; }
        /// <summary>
        /// The segment or route on the ground that the Spine follows. It does not belong to the Avenue.
        /// </summary>
        public IReadOnlySegment<Vector2, float> Line { get; }
        /// <summary>
        /// The length of the line. When the line gets longer or shorter, Nodes at its end stay there.
        /// </summary>
        public float Length { get; private set; }
        /// <summary>
        /// Whether the line is long enough for all Nodes. As long as it is not, the Length stays as it was and no lane
        /// of the Avenue has a shape.
        /// </summary>
        public bool IsFit { get; private set; }
        /// <summary>
        /// The Nodes of the lanes, together with those that were added alone.
        /// </summary>
        public IReadOnlyCollection<Node> Nodes => _places.Keys;

        // Internal --------------------
        // Nodes that are nearer to each other have no lane between them.
        internal const float MinGap = 0.1f;
        // How far a Node of another Avenue may lie before or behind an end and still be there: a little, and for each
        // unit of its distance to the side as much as both Spines can be turned to each other, which is 60 degrees.
        private const float MeetingGap = 0.05f;
        private const float MeetingSine = 0.8661f;
        private const float EndTolerance = 0.00001f;
        private const float SideStep = 0.0001f;
        // Another number after each change that shows on the ground.
        internal int Version { get; private set; }
        private readonly OffsetShaper _beside;
        private readonly LaneShaper _shaper;
        private readonly Dictionary<Node, SpinePoint> _places = new();
        private bool _isFollowing;


        // Content --------------------
        // Construction
        internal Spine(Avenue avenue, IReadOnlySegment<Vector2, float> line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            if (line.IsDisposed) throw new ArgumentException("The line is disposed.", nameof(line));
            if (!(line.Length >= MinGap * 2f)) throw new ArgumentException("The line is too short.", nameof(line));

            (Avenue, Line, Length, IsFit) = (avenue, line, line.Length, true);
            _shaper = new LaneShaper(this);
            _beside = new OffsetShaper(line);
            _beside.EventHub.Connect(this).OnUpdated(Follow).OnDisposing(avenue.Dispose);
        }

        // Nodes --------------------
        /// <summary>
        /// Adds a Node, which the Spine keeps in its place. A lane can start or end there, and so can the line of
        /// another Avenue whose lanes go on from this one.
        /// </summary>
        public Node AddNode(SpinePoint place)
        {
            Avenue.ThrowIfDisposed();
            place = Tidy(place);
            var node = new SpineNode(this);
            _places.Add(node, place);
            if (IsFit) node.Position = GetPosition(place);

            return node;
        }

        /// <summary>
        /// The place of a Node as if the Spine were straight.
        /// </summary>
        public SpinePoint GetPlace(Node node)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            return _places.TryGetValue(node, out var place)
                ? place
                : throw new ArgumentException("The Node is not one of the Spine.", nameof(node));
        }

        internal bool Has(Node node) => _places.ContainsKey(node);

        // Whether the Spine keeps it in its place. The others belong to another Avenue or to nobody.
        internal bool Owns(Node node) => node is SpineNode own && own.Spine == this;

        // What is very near to an end is at the end.
        internal SpinePoint Tidy(SpinePoint place)
        {
            var (along, side) = place;
            if (!(MathF.Abs(side) < float.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(place));
            var gap = Math.Max(UniMath.Epsilon, Length * EndTolerance);
            along = MathF.Abs(along) <= gap ? 0f : MathF.Abs(along - Length) <= gap ? Length : along;

            if (along != 0f && along != Length && !(along >= MinGap && along <= Length - MinGap))
                throw new ArgumentOutOfRangeException(
                    nameof(place), along, $"A Node lies at an end, or at least {MinGap} away from both.");
            return new SpinePoint(along, side);
        }

        // Where a Node lies that is new here, which only can be at an end.
        internal SpinePoint Find(Node node)
        {
            if (_places.TryGetValue(node, out var known)) return known;

            foreach (var along in new[] { 0f, Length })
            {
                var direction = GetDirection(along);
                var way = node.Position - GetPlainPosition(along, 0f);
                if (MathF.Abs(Vector2.Dot(way, direction)) > MeetingGap + way.Length() * MeetingSine
                    || !IsAcross(node, way)) continue;
                var side = way.Length() * MathF.Sign(Vector2.Dot(way, new Vector2(direction.Y, -direction.X)));
                return new SpinePoint(along, MathF.Round(side / SideStep) * SideStep);
            }

            throw new ArgumentException(
                "The Node of another Avenue does not lie at an end of the Spine.", nameof(node));
        }

        // Whether the way to a Node goes straight across the Spine that keeps it. Otherwise a Node far away would also
        // lie beside an end that is turned to it.
        private bool IsAcross(Node node, Vector2 way)
        {
            if (!(node is SpineNode { Spine: { IsFit: true } other }) || !other.Has(node)) return true;
            var (along, side) = other.GetPlace(node);
            var position = other.GetPlainPosition(along, side);

            return new[] { way.Length(), -way.Length() }.Any(step =>
                Vector2.Distance(position - other.GetPlainPosition(along, side + step), way) <= MeetingGap);
        }

        internal void SetPlace(Node node, SpinePoint place) => _places[node] = place;

        // Nobody uses it here any more.
        internal void Release(Node node)
        {
            if (!Owns(node)) _places.Remove(node);
            else if (node.IsIsolated)
            {
                _places.Remove(node);
                node.Dispose();
            }
        }

        // Places --------------------
        /// <summary>
        /// The position on the ground of a place in the Avenue.
        /// </summary>
        public Vector2 GetPosition(SpinePoint place) => new SpineFrame(this).GetPosition(place);

        /// <summary>
        /// The direction of the Spine at a distance along it.
        /// </summary>
        public Vector2 GetDirection(float along)
        {
            var hinges = Line.Hinges;
            if (hinges.Count < 2) throw new InvalidOperationException("The line has no length.");
            var (low, high) = (0, hinges.Count - 2);
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                if (hinges[middle].Distance <= along) low = middle;
                else high = middle - 1;
            }

            return Vector2.Normalize(hinges[low + 1].Position - hinges[low].Position);
        }

        // Without a look at other Avenues.
        internal Vector2 GetPlainPosition(float along, float side) =>
            _beside.TryGetPosition(along, side, out var position)
                ? position
                : throw new ArgumentOutOfRangeException(nameof(along), along, "It is not on the line.");

        // Lanes --------------------
        internal ShaperEntry<Vector2> CreateEntry(SpinePoint start, SpinePoint end)
        {
            var entry = _shaper.CreateEntry();
            LaneShaper.Write(entry, start, end);
            return entry;
        }

        // Updates --------------------
        // The line has another shape. An Avenue whose line starts here hears of it by its Node.
        private void Follow()
        {
            if (_isFollowing) return;
            _isFollowing = true;

            try
            {
                Fit();
                Refresh();
                foreach (var avenue in Avenue.FindFollowers()) avenue.Spine.Refresh();
            }
            finally
            {
                _isFollowing = false;
            }
        }

        // Only Nodes at the end can move along with it.
        internal void Fit()
        {
            var length = Line.Length;
            IsFit = length >= MinGap * 2f && _places.All(each =>
                each.Value.Along == Length || each.Value.Along <= length - MinGap || each.Key.IsIsolated);
            if (!IsFit || length == Length) return;

            foreach (var (node, place) in _places.ToArray())
                if (place.Along == Length) _places[node] = (length, place.Side);
            Length = length;
            Avenue.WritePlaces();
        }

        // Puts everything to its place on the ground again.
        internal void Refresh()
        {
            Version++;
            foreach (var node in _places.Keys.Where(node => node.IsDisposed).ToArray()) _places.Remove(node);

            if (IsFit)
            {
                var frame = new SpineFrame(this);
                foreach (var (node, place) in _places.ToArray())
                    if (Owns(node) && place.Along <= Length) node.Position = frame.GetPosition(place);
            }

            _shaper.Update();
        }

        // Lifetime
        // A Node that another Avenue still uses goes over to it, and otherwise stays where it is.
        internal void Dispose()
        {
            _beside.Dispose();
            _shaper.Dispose();

            foreach (var node in _places.Keys.OfType<SpineNode>().Where(Owns).ToArray())
            {
                node.Spine = Lane.FindAt(node).FirstOrDefault(lane => lane.Avenue != null)?.Avenue.Spine;
                if (node.Spine == null) node.DisposeWhenIsolated();
            }
            _places.Clear();
        }
    }
}
