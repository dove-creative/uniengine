using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.RouteSystem
{
    public class Clip<TPosition, TRotation> : SegmentBase<TPosition, TRotation>, IClip, ITerminalTolerance
    {
        // Front
        public new SegmentPin<TPosition, TRotation> From => (SegmentPin<TPosition, TRotation>)base.From;
        public new SegmentPin<TPosition, TRotation> To => (SegmentPin<TPosition, TRotation>)base.To;
        public IReadOnlySegment<TPosition, TRotation> SegmentSource { get; private set; }
        public bool IsForward { get; private set; } = true;
        public bool IsValid { get; private set; }
        /// <summary>
        /// The hinges of the source between both pins, and both ends. A change of the clip leaves the list as it is and
        /// makes a new one.
        /// </summary>
        public override IReadOnlyList<Hinge<TPosition, TRotation>> Hinges => _hinges ??= CutHinges();
        ISegmentPin IClip.From => From;
        ISegmentPin IClip.To => To;
        Geometry.IReadOnlySegment IClip.SegmentSource => SegmentSource;

        // Internal
        private readonly object _sourceListener = new();
        // Along the source.
        private float _startDistance;
        private float _endDistance;
        private IReadOnlyList<Hinge<TPosition, TRotation>> _hinges;


        // Content
        public Clip() { }
        public Clip(SegmentPin<TPosition, TRotation> from, SegmentPin<TPosition, TRotation> to)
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

        protected override void OnNodeConnecting(ConnectionSide side, INavNode node)
        {
            base.OnNodeConnecting(side, node);
            if (node is not SegmentPin<TPosition, TRotation> pin)
                throw new ArgumentException(
                    "A clip endpoint must be a segment pin with matching P and R types.", nameof(node));
            if (ReferenceEquals(pin.AnchorSegment, this))
                throw new ArgumentException("A clip cannot use itself as its source.", nameof(node));
        }

        protected override int OnNodeConnected(INavNode node)
        {
            node.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & (int)(RouteEvents.Shape | RouteEvents.Location)) != 0, () =>
                {
                    UpdateShape();
                    OnUpdated((int)GeoEvents.Shape);
                });
            UpdateShape();
            return (int)GeoEvents.Shape;
        }

        protected override int OnNodeDisconnected(INavNode node)
        {
            node.EventHub.Disconnect(this);
            UpdateShape();
            return (int)GeoEvents.Shape;
        }

        private protected override void OnToleranceChanged()
        {
            UpdateShape();
            OnUpdated((int)GeoEvents.Shape);
        }

        // Shape
        private void UpdateShape()
        {
            _hinges = null;
            if (SegmentSource != null && SegmentSource.IsDisposed)
            {
                Dispose();
                return;
            }

            var source = From?.AnchorSegment;
            if (source == null || !ReferenceEquals(source, To?.AnchorSegment) || ReferenceEquals(source, this))
                source = null;

            if (!ReferenceEquals(source, SegmentSource))
            {
                SegmentSource?.EventHub.Disconnect(_sourceListener);
                SegmentSource = source;
                if (source != null && !source.IsDisposed)
                    source.EventHub.Connect(_sourceListener).OnDisposing(Dispose);
            }

            IsValid = false;
            Length = 0f;
            if (source == null || source.IsDisposed || From.IsDisposed || To.IsDisposed) return;
            if (!From.Location.TryResolve(source.Length, Epsilon, out var start)
                || !To.Location.TryResolve(source.Length, Epsilon, out var end)
                || !source.TryGetPosition(From.Location, out _, Epsilon)
                || !source.TryGetPosition(To.Location, out _, Epsilon)) return;

            var length = System.Math.Abs(end - start);
            if (length <= Epsilon) return;

            (_startDistance, _endDistance) = (start, end);
            IsForward = start < end;
            Length = length;
            IsValid = true;
        }

        private IReadOnlyList<Hinge<TPosition, TRotation>> CutHinges()
        {
            if (!IsValid || !HingeReader.TryRead(this, 0f, true, 0f, out var start)
                || !HingeReader.TryRead(this, Length, true, Length, out var end))
                return Array.Empty<Hinge<TPosition, TRotation>>();

            var hinges = new List<Hinge<TPosition, TRotation>> { start };
            foreach (var each in IsForward ? SegmentSource.Hinges : SegmentSource.Hinges.Reverse())
            {
                var distance = (each.Distance - _startDistance) * (IsForward ? 1f : -1f);
                if (distance > Epsilon && distance < Length - Epsilon
                    && HingeReader.TryRead(this, distance, true, distance, out var hinge))
                    hinges.Add(hinge);
            }

            hinges.Add(end);
            return hinges.AsReadOnly();
        }

        // Queries, which the source answers
        private protected override bool ReadTransform(
            Location location, ref int hint, out TPosition position, out TRotation rotation, float epsilon)
        {
            position = default;
            rotation = default;
            if (!IsValid || !location.TryResolve(Length, epsilon, out var distance)) return false;

            // The length is rounded, so that the end could otherwise lie a little behind the one of the source.
            var sourceDistance = IsForward
                ? System.Math.Min(_startDistance + distance, _endDistance)
                : System.Math.Max(_startDistance - distance, _endDistance);
            var sourceForward = IsForward == location.IsForward;
            var directedDistance = sourceForward ? sourceDistance : SegmentSource.Length - sourceDistance;
            return SegmentSource.TryGetTransform(
                new Location(directedDistance, LocationKind.Distance, sourceForward),
                out position, out rotation, epsilon);
        }

        private protected override void FindLocation(ref LocationQuery query, TPosition position, float epsilon) =>
            TerminalPath.For(this).FindLocation(ref query, position, epsilon);

        public void Clear() => ClearNodes();

        protected override void OnDisposing()
        {
            _hinges = null;
            SegmentSource?.EventHub.Disconnect(_sourceListener);
            SegmentSource = null;
            IsValid = false;
            Length = 0f;
        }
    }
}
