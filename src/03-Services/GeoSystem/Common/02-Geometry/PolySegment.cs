using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.Geometry
{
    public abstract class PolySegment<TPosition, TRotation>
        : Segment<TPosition, TRotation>, IPolySegment<TPosition, TRotation>, IShapedSegment
    {
        // Front
        /// <summary>
        /// The places that the shaper made, which stay the same list for the life of the segment.
        /// </summary>
        public override IReadOnlyList<Hinge<TPosition, TRotation>> Hinges => _readOnlyHinges;
        public override IDictionary<string, float> Values => _values;
        public override IList<ControlHandle<TPosition>> Handles => _handles;

        // Control
        public IShaper<TPosition> Shaper
        {
            get => _shaper;
            set
            {
                ThrowIfNotEditable();
                if (value == null) throw new ArgumentNullException(nameof(value));
                if (ReferenceEquals(value, _shaper)) return;
                ValidateShaper(value, From, To);

                Follow(value);
                Unfollow(_shaper);
                _shaper = value;
                OnInputsChanged();
            }
        }

        // Internal
        object IShapedSegment.Shaper => _shaper;
        bool IShapedSegment.MovesEnds => _shaper.MovesEnds;

        internal virtual bool TryGetTransformWithHint(Location location, ref int index,
            out TPosition position, out TRotation rotation, float? epsilon) =>
            TryGetTransform(location, out position, out rotation, epsilon);

        private IShaper<TPosition> _shaper;
        private readonly SegmentValues _values;
        private readonly HandleCollection _handles;
        private readonly List<Hinge<TPosition, TRotation>> _hinges = new();
        private readonly IReadOnlyList<Hinge<TPosition, TRotation>> _readOnlyHinges;
        // The ends that somebody else put somewhere. The shaper leaves them there until an input of the segment itself
        // changes, so that two segments never pull a Node to and fro.
        private readonly HashSet<object> _takenEnds = new();
        private bool _isMovingEnds;
        private int _shapeNumber;
        private readonly HashSet<ControlHandle<TPosition>> _subscribedHandles = new(new HandleComparer());

        private sealed class HandleComparer : IEqualityComparer<ControlHandle<TPosition>>
        {
            public bool Equals(ControlHandle<TPosition> x, ControlHandle<TPosition> y) => ReferenceEquals(x, y);
            public int GetHashCode(ControlHandle<TPosition> obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private class HandleCollection : Collection<ControlHandle<TPosition>>
        {
            private readonly PolySegment<TPosition, TRotation> _owner;


            public HandleCollection(PolySegment<TPosition, TRotation> owner) => _owner = owner;

            protected override void InsertItem(int index, ControlHandle<TPosition> item)
            {
                _owner.ThrowIfNotEditable();
                _owner.ValidateHandle(item);
                base.InsertItem(index, item);
                _owner.OnHandlesChanged();
            }

            protected override void SetItem(int index, ControlHandle<TPosition> item)
            {
                _owner.ThrowIfNotEditable();
                _owner.ValidateHandle(item);
                if (ReferenceEquals(this[index], item)) return;
                base.SetItem(index, item);
                _owner.OnHandlesChanged();
            }

            protected override void RemoveItem(int index)
            {
                _owner.ThrowIfNotEditable();
                base.RemoveItem(index);
                _owner.OnHandlesChanged();
            }

            protected override void ClearItems()
            {
                _owner.ThrowIfNotEditable();
                if (Count == 0) return;
                base.ClearItems();
                _owner.OnHandlesChanged();
            }
        }


        // Content --------------------
        // Construction
        protected PolySegment(IShaper<TPosition> shaper)
        {
            _shaper = shaper ?? throw new ArgumentNullException(nameof(shaper));
            _values = new SegmentValues(ThrowIfNotEditable, OnInputsChanged);
            _handles = new HandleCollection(this);
            _readOnlyHinges = _hinges.AsReadOnly();
            Follow(shaper);
        }

        // Shaper
        private void ValidateShaper(IShaper<TPosition> shaper, params object[] ends)
        {
            GeoDependency.Validate(this, shaper);
            if (!shaper.MovesEnds) return;

            // What the shaper reads must not depend on a Node that it moves.
            foreach (var end in ends)
            {
                if (end == null) continue;
                GeoLock.ThrowIfLocked(end);
                GeoDependency.Validate(end, shaper);
            }
        }

        private void Follow(IShaper<TPosition> shaper)
        {
            if (shaper is not IEventSubject<int> subject) return;

            subject.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, OnShapeChanged)
                .OnDisposing(OnShapeChanged);
        }

        private void Unfollow(IShaper<TPosition> shaper)
        {
            if (shaper is IEventSubject<int> subject) subject.EventHub.Disconnect(this);
        }

        // Connections
        protected override void OnNodeConnecting(ConnectionSide side, INavNode node)
        {
            base.OnNodeConnecting(side, node);
            ValidateShaper(_shaper, node);
        }

        protected virtual void ValidateHandle(ControlHandle<TPosition> handle)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));
            if (handle.IsDisposed) throw new ArgumentException("The handle is disposed.", nameof(handle));
        }

        protected override int OnNodeConnected(INavNode node)
        {
            node.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, () => OnNodeMoved(node));
            _takenEnds.Clear();
            RebuildShape();
            return (int)GeoEvents.Shape;
        }

        protected override int OnNodeDisconnected(INavNode node)
        {
            node.EventHub.Disconnect(this);
            _takenEnds.Clear();
            RebuildShape();
            return (int)GeoEvents.Shape;
        }

        private void OnHandlesChanged()
        {
            var current = new HashSet<ControlHandle<TPosition>>(_handles, new HandleComparer());
            foreach (var handle in _subscribedHandles.ToArray())
            {
                if (current.Contains(handle)) continue;
                handle.EventHub.Disconnect(this);
                _subscribedHandles.Remove(handle);
            }
            foreach (var handle in current)
            {
                if (!_subscribedHandles.Add(handle)) continue;
                handle.EventHub.Connect(this)
                    .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, OnInputsChanged)
                    .OnDisposing(OnInputsChanged);
            }
            OnInputsChanged();
        }

        // Shape
        private void OnInputsChanged()
        {
            _takenEnds.Clear();
            OnShapeChanged();
        }

        private void OnNodeMoved(INavNode node)
        {
            if (_isMovingEnds) return;
            _takenEnds.Add(node);
            OnShapeChanged();
        }

        private void OnShapeChanged()
        {
            if (IsDisposed) return;
            try { RebuildShape(); }
            finally { OnUpdated((int)GeoEvents.Shape); }
        }

        private void RebuildShape()
        {
            var number = ++_shapeNumber;
            ClearShape();
            if (IsDisposed || From == null || To == null || _handles.Any(handle => handle.IsDisposed)) return;

            var from = From.Position;
            var to = To.Position;
            var positions = new List<TPosition>();
            var handles = _handles.Select(handle => handle.Position).ToArray();
            if (!_shaper.TryShape(from, to, _values, handles, positions) || positions.Count < 2) return;
            var (start, end) = (positions[0], positions[positions.Count - 1]);
            if (!CanStart(From, start) || !CanStart(To, end)) return;

            var hinges = new List<Hinge<TPosition, TRotation>>();
            if (!TryBuildHinges(positions, hinges, out var length)
                || hinges.Count < 2 || !Location.IsFinite(length) || length <= 0f) return;
            _hinges.AddRange(hinges);
            Length = length;
            _takenEnds.Clear();

            // Others hear of the Nodes when this shape is complete. They may also change the segment, which then has a
            // newer shape, or put a Node somewhere else.
            MoveEnds(start, end, number);
            if (number == _shapeNumber && (!IsAt(From, start) || !IsAt(To, end))) ClearShape();
        }

        private void ClearShape()
        {
            _hinges.Clear();
            Length = 0f;
        }

        // Ends
        private bool IsAt(INode<TPosition> node, TPosition position) =>
            node != null && EqualityComparer<TPosition>.Default.Equals(node.Position, position);

        // Whether the shape can start or end at a position, with its Node there.
        private bool CanStart(INode<TPosition> node, TPosition position) =>
            IsAt(node, position) || (_shaper.MovesEnds && !_takenEnds.Contains(node) && CanMove(node));

        // A Pin is always where it is pinned to, and a locked Node stays where it is.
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

        private protected abstract bool TryBuildHinges(
            IReadOnlyList<TPosition> positions,
            List<Hinge<TPosition, TRotation>> hinges,
            out float length);

        // Lifetime
        protected override void OnDisposing()
        {
            Unfollow(_shaper);
            foreach (var handle in _subscribedHandles) handle.EventHub.Disconnect(this);
            _subscribedHandles.Clear();
            ClearShape();
            base.OnDisposing();
        }
    }
}
