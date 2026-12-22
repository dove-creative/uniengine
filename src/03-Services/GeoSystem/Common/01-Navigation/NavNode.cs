using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.Navigation
{
    public class NavNode : INavNode, INavNodeConnections, IGeoLockable
    {
        // Front
        public IReadOnlyList<INavSegment> Segments { get; }
        public bool IsIsolated => _segments.Count == 0;
        IEnumerable<INavSegment> INavNode.Segments => Segments;
        IEnumerable<IReadOnlyNavSegment> IReadOnlyNavNode.Segments => Segments;

        // Property
        public PropertyBag Properties => _properties ??= new();
        public bool IsDisposed => _disposeRequested || EventHubInstance.IsDisposed;
        public IEventHub<int> EventHub => EventHubInstance;
        protected EventHub<int> EventHubInstance { get; }

        // Control
        public virtual bool IsLocked { get; set; }

        // Internal
        private PropertyBag _properties;
        private readonly List<INavSegment> _segments = new();
        private bool _disposeRequested;


        // Content
        public NavNode()
        {
            Segments = _segments.AsReadOnly();
            EventHubInstance = new EventHub<int>(this);
        }

        public void ConnectSegment(INavSegment segment, ConnectionSide side)
        {
            ThrowIfDisposed();
            if (segment == null) throw new ArgumentNullException(nameof(segment));
            if (_segments.Any(item => ReferenceEquals(item, segment)))
                throw new ArgumentException("The segment is already connected.", nameof(segment));

            segment.ConnectNode(side, this);
        }

        public void DisconnectSegment(INavSegment segment)
        {
            if (segment == null || !_segments.Any(item => ReferenceEquals(item, segment))) return;
            segment.DisconnectNode(this);
        }

        public void ClearSegments()
        {
            GeoLock.ThrowIfLocked(this);
            GeoLock.ThrowIfAnyLocked(_segments);

            List<Exception> errors = null;
            foreach (var segment in _segments.ToArray())
            {
                try { segment.DisconnectNode(this); }
                catch (Exception error) { (errors ??= new()).Add(error); }
            }
            if (errors != null) throw new AggregateException(errors);
        }

        void INavNodeConnections.ValidateSegment(INavSegment segment)
        {
            ThrowIfNotEditable();
            OnSegmentConnecting(segment);
        }

        void INavNodeConnections.ConnectSegmentInternal(INavSegment segment) => _segments.Add(segment);
        void INavNodeConnections.DisconnectSegmentInternal(INavSegment segment) =>
            _segments.RemoveAll(item => ReferenceEquals(item, segment));
        // Puts the connections in an order that they had elsewhere. Nobody hears of it.
        internal void SortSegments(Func<INavSegment, int> getOrder)
        {
            var sorted = _segments.OrderBy(getOrder).ToArray();
            for (int i = 0; i < sorted.Length; i++) _segments[i] = sorted[i];
        }

        void INavNodeConnections.NotifyConnectionChanged(int events) => OnUpdated(events);

        protected virtual void OnSegmentConnecting(INavSegment segment) { }
        protected virtual void OnDisposing() { }

        protected void OnUpdated(int events)
        {
            if (!IsDisposed) EventHubInstance.Update(events);
        }

        protected void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
        }

        protected void ThrowIfNotEditable()
        {
            ThrowIfDisposed();
            GeoLock.ThrowIfLocked(this);
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            GeoLock.ThrowIfLocked(this);
            GeoLock.ThrowIfAnyLocked(_segments);

            _disposeRequested = true;
            try
            {
                OnDisposing();
            }
            finally
            {
                try { ClearSegments(); }
                finally { EventHubInstance.Dispose(); }
            }
        }

        public string FormatLogMessage(string message) => $"[{GetType().Name}] {message}";
    }
}
