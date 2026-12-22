using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// A segment that is made of its hinges. A derived one decides where they are, and says so with GeoEvents.Shape.
    /// Every place, rotation and location follows from them.
    /// </summary>
    public abstract class Segment<TPosition, TRotation> : NavSegment, ISegment<TPosition, TRotation>
    {
        // Front
        public new INode<TPosition> From => (INode<TPosition>)base.From;
        public new INode<TPosition> To => (INode<TPosition>)base.To;
        public new IEnumerable<INode<TPosition>> Nodes => base.Nodes.Cast<INode<TPosition>>();
        IReadOnlyNode<TPosition> IReadOnlySegment<TPosition>.From => From;
        IReadOnlyNode<TPosition> IReadOnlySegment<TPosition>.To => To;
        IEnumerable<IReadOnlyNode<TPosition>> IReadOnlySegment<TPosition>.Nodes => Nodes;
        /// <summary>
        /// The points of the segment. The Distance of the last one is the Length.
        /// </summary>
        public abstract IReadOnlyList<Hinge<TPosition, TRotation>> Hinges { get; }
        public virtual IDictionary<string, float> Values => EmptySegmentInputs<TPosition>.Values;
        public virtual IList<ControlHandle<TPosition>> Handles => EmptySegmentInputs<TPosition>.Handles;

        // Control
        public float Epsilon
        {
            get => _epsilon;
            set
            {
                ThrowIfNotEditable();
                Location.ValidateEpsilon(value);
                if (_epsilon == value) return;
                _epsilon = value;
                OnToleranceChanged();
            }
        }

        // Internal
        private readonly ISegmentSpace<TPosition, TRotation> _space;
        private float _epsilon = UniMath.Epsilon;


        // Content --------------------
        // Construction
        protected Segment(ISegmentSpace<TPosition, TRotation> space) : base(0f) =>
            _space = space ?? throw new ArgumentNullException(nameof(space));

        // A segment that shows a part of another one asks that one, and needs no space itself.
        private protected Segment() : base(0f) { }

        protected override void OnNodeConnecting(ConnectionSide side, INavNode node)
        {
            if (node is not INode<TPosition>)
                throw new ArgumentException("The node must use the same position type as the segment.", nameof(node));
            GeoDependency.Validate(this, node);
        }

        protected virtual void OnToleranceChanged() => OnUpdated((int)GeoEvents.Shape);

        // Shape
        /// <summary>
        /// Replaces hinges by those of a way through the positions, and returns its length. Repeated positions count
        /// once. Without two different ones, or with one that is not finite, there are no hinges and the length is 0.
        /// </summary>
        protected float BuildHinges(IReadOnlyList<TPosition> positions, List<Hinge<TPosition, TRotation>> hinges)
        {
            hinges.Clear();
            var length = 0f;
            try { length = Build(); }
            finally { if (length == 0f) hinges.Clear(); }

            return length;

            float Build()
            {
                if (positions.Count == 0 || !_space.IsFinite(positions[0])) return 0f;

                var (from, rotation, distance, start) = (positions[0], default(TRotation), 0d, 0f);
                for (int i = 1; i < positions.Count; i++)
                {
                    var to = positions[i];
                    if (!_space.IsFinite(to)) return 0f;
                    if (EqualityComparer<TPosition>.Default.Equals(from, to)) continue;

                    rotation = _space.GetRotation(from, to);
                    hinges.Add(new Hinge<TPosition, TRotation>(from, rotation, start));
                    distance += Math.Sqrt(_space.GetDistanceSquared(from, to));
                    var end = (float)distance;
                    if (!Location.IsFinite(end) || end <= start) return 0f;
                    (from, start) = (to, end);
                }

                if (hinges.Count != 0) hinges.Add(new Hinge<TPosition, TRotation>(from, rotation, start));
                return start;
            }
        }

        // Places
        public bool TryGetPosition(Location location, out TPosition position, float? epsilon = null) =>
            TryGetTransform(location, out position, out _, epsilon);

        public bool TryGetTransform(
            Location location, out TPosition position, out TRotation rotation, float? epsilon = null)
        {
            var hint = -1;
            return TryGetTransform(location, ref hint, out position, out rotation, epsilon);
        }

        /// <summary>
        /// Looks first at the piece that the hint names, and leaves there the one that has the place.
        /// </summary>
        internal bool TryGetTransform(
            Location location, ref int hint, out TPosition position, out TRotation rotation, float? epsilon)
        {
            ThrowIfDisposed();
            var tolerance = epsilon ?? Epsilon;
            Location.ValidateEpsilon(tolerance);
            return ReadTransform(location, ref hint, out position, out rotation, tolerance);
        }

        private protected virtual bool ReadTransform(
            Location location, ref int hint, out TPosition position, out TRotation rotation, float epsilon)
        {
            (position, rotation) = (default, default);
            var hinges = Hinges;
            var last = hinges.Count - 2;
            if (last < 0 || Length <= epsilon || !location.TryResolve(Length, epsilon, out var distance)) return false;

            if (hint < 0 || hint > last) hint = 0;
            var (from, to) = (hinges[hint], hinges[hint + 1]);
            if (!IsOnPiece(hint))
            {
                hint = FindPiece();
                (from, to) = (hinges[hint], hinges[hint + 1]);
            }

            var rate = ((double)distance - from.Distance) / ((double)to.Distance - from.Distance);
            position = _space.Lerp(from.Position, to.Position, rate);
            rotation = location.IsForward ? from.Rotation : _space.Reverse(from.Rotation);
            return true;

            // At a hinge it is the piece ahead.
            bool IsOnPiece(int index) =>
                (index == 0 || distance > from.Distance || (distance == from.Distance && location.IsForward))
                && (index == last || distance < to.Distance || (distance == to.Distance && !location.IsForward));

            int FindPiece()
            {
                int low = 0, high = last;
                while (low < high)
                {
                    var middle = low + (high - low) / 2;
                    var end = hinges[middle + 1].Distance;
                    if (distance > end || (location.IsForward && distance == end)) low = middle + 1;
                    else high = middle;
                }

                return low;
            }
        }

        // Locations
        public bool TryGetLocation(
            TPosition position,
            out Location location,
            bool isForward = true,
            LocationKind kind = LocationKind.Distance,
            float? epsilon = null) =>
            TryGetLocation(position, 0f, Location.IsFinite(Length) ? Length : 0f,
                out location, out _, isForward, kind, epsilon);

        public bool TryGetLocation(
            TPosition position,
            float startDistance,
            float endDistance,
            out Location location,
            out double errorSquared,
            bool isForward = true,
            LocationKind kind = LocationKind.Distance,
            float? epsilon = null)
        {
            ThrowIfDisposed();
            var tolerance = epsilon ?? Epsilon;
            var query = new LocationQuery(Length, startDistance, endDistance, isForward, kind, tolerance);
            if (query.HasValidLength) FindLocation(ref query, position, tolerance);
            return query.TryGetResult(out location, out errorSquared);
        }

        private protected virtual void FindLocation(ref LocationQuery query, TPosition position, float epsilon)
        {
            if (!_space.IsFinite(position)) return;

            var hinges = Hinges;
            for (int i = 0; i < hinges.Count - 1; i++)
            {
                var (from, to) = (hinges[i], hinges[i + 1]);
                var low = Math.Max(query.MinDistance, from.Distance);
                var high = Math.Min(query.MaxDistance, to.Distance);
                if (low > high || to.Distance <= from.Distance) continue;

                var length = (double)to.Distance - from.Distance;
                var rate = Math.Clamp(_space.GetNearestRate(from.Position, to.Position, position),
                    (low - from.Distance) / length, (high - from.Distance) / length);
                var distance = Math.Clamp(from.Distance + rate * length, low, high);
                query.Consider(distance, _space.GetDistanceSquared(
                    position, _space.Lerp(from.Position, to.Position, rate)));
            }
        }
    }
}
