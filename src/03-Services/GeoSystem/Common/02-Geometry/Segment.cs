using System;
using System.Collections.Generic;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// A segment that is made of its hinges. It is a straight line between its nodes until it gets the entry of a
    /// shaper, which then decides where they are. Every place, rotation and location follows from them.
    /// </summary>
    public class Segment<TPosition, TRotation> : SegmentBase<TPosition, TRotation>, IShapedSegment<TPosition>
    {
        // Front
        /// <summary>
        /// The points of the segment, which stay the same list for its life. The Distance of the last one is the
        /// Length.
        /// </summary>
        public override IReadOnlyList<Hinge<TPosition, TRotation>> Hinges => _readOnlyHinges;

        // Control
        /// <summary>
        /// The inputs of the shaper that decides the shape, or null for a straight line. An entry belongs to one
        /// segment at most.
        /// </summary>
        public ShaperEntry<TPosition> ShaperEntry
        {
            get => _shaperEntry;
            set
            {
                ThrowIfNotEditable();
                if (ReferenceEquals(value, _shaperEntry)) return;
                if (value != null) ValidateShaper(value.Shaper, From, To);

                value?.Attach(this);
                _shaperEntry?.Detach();
                _shaperEntry = value;
                OnInputsChanged();
            }
        }

        // Internal
        object IShapedSegment.Shaper => _shaperEntry?.Shaper;
        bool IShapedSegment.MovesEnds => MovesEnds;
        private bool MovesEnds => _shaperEntry is { Shaper: { MovesEnds: true } };

        private readonly ISegmentSpace<TPosition, TRotation> _space;
        private readonly List<Hinge<TPosition, TRotation>> _hinges = new(2);
        private readonly IReadOnlyList<Hinge<TPosition, TRotation>> _readOnlyHinges;
        private ShaperEntry<TPosition> _shaperEntry;
        // The ends that somebody else put somewhere. The shaper leaves them there until an input of the segment itself
        // changes, so that two segments never pull a node to and fro.
        private bool _isFromTaken;
        private bool _isToTaken;
        private bool _isMovingEnds;
        private int _shapeNumber;


        // Content --------------------
        // Construction
        public Segment(ISegmentSpace<TPosition, TRotation> space, ShaperEntry<TPosition> shaperEntry = null)
        {
            _space = space ?? throw new ArgumentNullException(nameof(space));
            _readOnlyHinges = _hinges.AsReadOnly();
            shaperEntry?.Attach(this);
            _shaperEntry = shaperEntry;
        }

        public Segment(
            ISegmentSpace<TPosition, TRotation> space,
            INode<TPosition> from,
            INode<TPosition> to,
            ShaperEntry<TPosition> shaperEntry = null) : this(space, shaperEntry)
        {
            try
            {
                if (from != null) ConnectNode(ConnectionSide.From, from);
                if (to != null) ConnectNode(ConnectionSide.To, to);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Connections
        protected override void OnNodeConnecting(ConnectionSide side, INavNode node)
        {
            base.OnNodeConnecting(side, node);
            if (_shaperEntry != null) ValidateShaper(_shaperEntry.Shaper, node);
        }

        private void ValidateShaper(IShaper<TPosition> shaper, params object[] ends)
        {
            GeoDependency.Validate(this, shaper);
            if (!shaper.MovesEnds) return;

            // What the shaper reads must not depend on a node that it moves.
            foreach (var end in ends)
            {
                if (end == null) continue;
                GeoLock.ThrowIfLocked(end);
                GeoDependency.Validate(end, shaper);
            }
        }

        protected override int OnNodeConnected(INavNode node)
        {
            node.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, () => OnNodeMoved(node));
            (_isFromTaken, _isToTaken) = (false, false);
            RebuildShape();
            return (int)GeoEvents.Shape;
        }

        protected override int OnNodeDisconnected(INavNode node)
        {
            node.EventHub.Disconnect(this);
            (_isFromTaken, _isToTaken) = (false, false);
            RebuildShape();
            return (int)GeoEvents.Shape;
        }

        private void OnNodeMoved(INavNode node)
        {
            if (_isMovingEnds) return;
            if (ReferenceEquals(node, From)) _isFromTaken = true;
            else _isToTaken = true;
            UpdateShape();
        }

        // Inputs
        void IShapedSegment.ThrowIfInputsNotEditable() => ThrowIfNotEditable();
        void IShapedSegment.OnInputsChanged() => OnInputsChanged();
        void IShapedSegment.OnShaperChanged() => UpdateShape();

        private void OnInputsChanged()
        {
            (_isFromTaken, _isToTaken) = (false, false);
            UpdateShape();
        }

        // Shape --------------------
        private protected void UpdateShape()
        {
            if (IsDisposed) return;
            try { RebuildShape(); }
            finally { OnUpdated((int)GeoEvents.Shape); }
        }

        private void RebuildShape()
        {
            var number = ++_shapeNumber;
            ClearShape();
            if (IsDisposed || From == null || To == null) return;
            if (_shaperEntry == null)
            {
                Length = BuildHinges(new[] { From.Position, To.Position });
                return;
            }

            var positions = new List<TPosition>();
            if (!_shaperEntry.TryShape(From.Position, To.Position, positions) || positions.Count < 2) return;
            var (start, end) = (positions[0], positions[positions.Count - 1]);
            if (!CanStart(From, start, _isFromTaken) || !CanStart(To, end, _isToTaken)) return;

            Length = BuildHinges(positions);
            if (_hinges.Count == 0) return;
            (_isFromTaken, _isToTaken) = (false, false);

            // Others hear of the nodes when this shape is complete. They may also change the segment, which then has a
            // newer shape, or put a node somewhere else.
            MoveEnds(start, end, number);
            if (number == _shapeNumber && (!IsAt(From, start) || !IsAt(To, end))) ClearShape();
        }

        private void ClearShape()
        {
            _hinges.Clear();
            Length = 0f;
        }

        // Makes the hinges of a way through the positions, and returns its length. Repeated positions count once.
        // Without two different ones, or with one that is not finite, there are no hinges and the length is 0.
        private float BuildHinges(IReadOnlyList<TPosition> positions)
        {
            var length = 0f;
            try { length = Build(); }
            finally { if (length == 0f) _hinges.Clear(); }

            return length;

            float Build()
            {
                if (!_space.IsFinite(positions[0])) return 0f;

                var (from, rotation, distance, start) = (positions[0], default(TRotation), 0d, 0f);
                for (int i = 1; i < positions.Count; i++)
                {
                    var to = positions[i];
                    if (!_space.IsFinite(to)) return 0f;
                    if (EqualityComparer<TPosition>.Default.Equals(from, to)) continue;

                    rotation = _space.GetRotation(from, to);
                    _hinges.Add(new Hinge<TPosition, TRotation>(from, rotation, start));
                    distance += Math.Sqrt(_space.GetDistanceSquared(from, to));
                    var end = (float)distance;
                    if (!Location.IsFinite(end) || end <= start) return 0f;
                    (from, start) = (to, end);
                }

                if (_hinges.Count != 0) _hinges.Add(new Hinge<TPosition, TRotation>(from, rotation, start));
                return start;
            }
        }

        // Ends
        private bool IsAt(INode<TPosition> node, TPosition position) =>
            node != null && EqualityComparer<TPosition>.Default.Equals(node.Position, position);

        // Whether the shape can start or end at a position, with its node there.
        private bool CanStart(INode<TPosition> node, TPosition position, bool isTaken) =>
            IsAt(node, position) || (MovesEnds && !isTaken && CanMove(node));

        // A pin is always where it is pinned to, and a locked node stays where it is.
        private protected virtual bool CanMove(INode<TPosition> node) => node is Node<TPosition> { IsLocked: false };
        private protected virtual void Move(INode<TPosition> node, TPosition position) =>
            ((Node<TPosition>)node).Position = position;

        private void MoveEnds(TPosition start, TPosition end, int number)
        {
            if (IsAt(From, start) && IsAt(To, end)) return;
            var wasMoving = _isMovingEnds;
            _isMovingEnds = true;

            try
            {
                if (!IsAt(From, start)) Move(From, start);
                if (number == _shapeNumber && To != null && !IsAt(To, end)) Move(To, end);
            }
            finally
            {
                _isMovingEnds = wasMoving;
            }
        }

        // Places --------------------
        private protected override bool ReadTransform(
            Location location, ref int hint, out TPosition position, out TRotation rotation, float epsilon)
        {
            (position, rotation) = (default, default);
            var last = _hinges.Count - 2;
            if (last < 0 || Length <= epsilon || !location.TryResolve(Length, epsilon, out var distance)) return false;

            if (hint < 0 || hint > last) hint = 0;
            var (from, to) = (_hinges[hint], _hinges[hint + 1]);
            if (!IsOnPiece(hint))
            {
                hint = FindPiece();
                (from, to) = (_hinges[hint], _hinges[hint + 1]);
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
                    var end = _hinges[middle + 1].Distance;
                    if (distance > end || (location.IsForward && distance == end)) low = middle + 1;
                    else high = middle;
                }

                return low;
            }
        }

        private protected override void FindLocation(ref LocationQuery query, TPosition position, float epsilon)
        {
            if (!_space.IsFinite(position)) return;

            for (int i = 0; i < _hinges.Count - 1; i++)
            {
                var (from, to) = (_hinges[i], _hinges[i + 1]);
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

        // Lifetime
        protected override void OnDisposing()
        {
            _shaperEntry?.Detach();
            _shaperEntry = null;
            ClearShape();
            base.OnDisposing();
        }
    }
}
