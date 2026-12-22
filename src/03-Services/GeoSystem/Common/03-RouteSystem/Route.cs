using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.RouteSystem
{
    public class Route : IRoute, IGeoLockable
    {
        // Front
        public IReadOnlyList<ISegmentView> Views { get; }
        public INode From => _views.Count == 0 ? _from : GetEnd(_views[0], true);
        public INode To => _views.Count == 0 ? _to : GetEnd(_views[^1], false);

        public IEnumerable<INode> Nodes
        {
            get
            {
                var nodes = new HashSet<INode>(new ReferenceComparer<INode>());
                if (_views.Count == 0)
                {
                    if (_from != null && nodes.Add(_from)) yield return _from;
                    if (_to != null && nodes.Add(_to)) yield return _to;
                }
                else
                {
                    foreach (var view in _views)
                        foreach (var node in view.Source.Nodes.Cast<INode>())
                            if (node != null && nodes.Add(node)) yield return node;
                }
            }
        }
        public bool IsIsolated => _views.Count == 0 && _from == null && _to == null;
        IReadOnlyNode IReadOnlySegment.From => From;
        IReadOnlyNode IReadOnlySegment.To => To;
        IEnumerable<IReadOnlyNode> IReadOnlySegment.Nodes => Nodes;
        public float Length { get; private set; }

        // Property
        public PropertyBag Properties => _properties ??= new();
        public IEventHub<int> EventHub => _eventHub;
        public bool IsDisposed => _disposeRequested || _eventHub.IsDisposed;

        // Control
        public TraversalOptions TraversalOptions
        {
            get => _traversalOptions;
            set
            {
                ThrowIfNotEditable();
                if ((value & ~TraversalOptions.Both) != 0)
                    throw new ArgumentOutOfRangeException(nameof(value));
                if (_traversalOptions == value) return;
                _traversalOptions = value;
                Notify((int)GeoEvents.Traversal);
            }
        }
        public float CostPerUnit
        {
            get => _costPerUnit;
            set
            {
                ThrowIfNotEditable();
                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                    throw new ArgumentOutOfRangeException(nameof(value));
                if (_costPerUnit == value) return;
                _costPerUnit = value;
                Notify((int)GeoEvents.Traversal);
            }
        }
        public bool IsLocked { get; set; }

        // Internal
        internal TerminalPath TerminalPath => _terminalPath ??= new TerminalPath(this);
        internal virtual float TerminalEpsilon => BlackThunder.UniEngine.Mathematics.UniMath.Epsilon;
        private TerminalPath _terminalPath;
        protected delegate bool FindPath(INode from, INode to, out Navigation.Path path);
        private readonly FindPath _findPath;
        private readonly EventHub<int> _eventHub;
        private readonly List<ISegmentView> _views = new();
        private Dictionary<IReadOnlySegment, int> _sources = new(new ReferenceComparer<IReadOnlySegment>());
        private HashSet<INode> _anchors = new(new ReferenceComparer<INode>());
        private readonly object _anchorListener = new();
        private INode _from;
        private INode _to;
        private PropertyBag _properties;
        private TraversalOptions _traversalOptions = TraversalOptions.Both;
        private float _costPerUnit = 1f;
        private bool _disposeRequested;

        private class ReferenceComparer<T> : IEqualityComparer<T> where T : class
        {
            public bool Equals(T x, T y) => ReferenceEquals(x, y);
            public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private readonly struct StoredView : ISegmentView
        {
            public IReadOnlySegment Source { get; }
            public bool IsForward { get; }


            public StoredView(IReadOnlySegment source, bool isForward)
            {
                Source = source;
                IsForward = isForward;
            }
        }


        // Content --------------------
        // Construction
        public Route() : this(new DijkstraPathfinder()) { }
        public Route(IPathfinder pathfinder) : this(Bind(pathfinder)) { }

        protected Route(FindPath findPath)
        {
            _findPath = findPath ?? throw new ArgumentNullException(nameof(findPath));
            Views = _views.AsReadOnly();
            _eventHub = new EventHub<int>(this);
        }

        private static FindPath Bind(IPathfinder pathfinder)
        {
            if (pathfinder == null) throw new ArgumentNullException(nameof(pathfinder));
            return (INode from, INode to, out Navigation.Path path) =>
                pathfinder.TryPathfind(from, new[] { to }, out path);
        }

        // Endpoints
        private static INode GetEnd(ISegmentView view, bool isStart) =>
            (INode)(view.IsForward == isStart ? view.Source.From : view.Source.To);

        public bool TryConnectNode(ConnectionSide side, INavNode node)
        {
            ThrowIfNotEditable();
            ValidateSide(side);
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (node is not INode endpoint)
                throw new ArgumentException("A route requires a geometry node.", nameof(node));
            ValidateNode(endpoint);

            var current = side == ConnectionSide.From ? From : To;
            if (ReferenceEquals(current, node)) return true;
            var from = side == ConnectionSide.From ? endpoint : From;
            var to = side == ConnectionSide.To ? endpoint : To;
            if (from != null) ValidateNode(from);
            if (to != null) ValidateNode(to);

            var views = new List<ISegmentView>();
            if (from != null && to != null && !ReferenceEquals(from, to))
            {
                if (!_findPath(from, to, out var path)) return false;
                views = ValidatePath(path, from, to);
            }

            var events = GeoEvents.Connect | GeoEvents.Shape;
            if (current != null || _views.Count != 0) events |= GeoEvents.Disconnect;
            Replace(views, from, to, (int)events);
            return true;
        }

        public void ConnectNode(ConnectionSide side, INavNode node)
        {
            if (!TryConnectNode(side, node))
                throw new InvalidOperationException("No traversable path connects the requested route endpoints.");
        }

        public void DisconnectNode(ConnectionSide side)
        {
            ThrowIfNotEditable();
            ValidateSide(side);
            if ((side == ConnectionSide.From ? From : To) == null) return;
            Replace(
                new List<ISegmentView>(),
                side == ConnectionSide.From ? null : From,
                side == ConnectionSide.To ? null : To,
                (int)(GeoEvents.Disconnect | GeoEvents.Shape));
        }

        public void DisconnectNode(INavNode node)
        {
            ThrowIfNotEditable();
            if (node == null) return;
            var from = From;
            var to = To;
            if (!ReferenceEquals(from, node) && !ReferenceEquals(to, node)) return;
            Replace(
                new List<ISegmentView>(),
                ReferenceEquals(from, node) ? null : from,
                ReferenceEquals(to, node) ? null : to,
                (int)(GeoEvents.Disconnect | GeoEvents.Shape));
        }

        public bool IsFromNode(IReadOnlyNavNode node)
        {
            ThrowIfDisposed();
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (ReferenceEquals(node, From)) return true;
            if (ReferenceEquals(node, To)) return false;
            throw new ArgumentException("The node is not an endpoint of this route.", nameof(node));
        }

        public IReadOnlyNavNode GetCounterNode(IReadOnlyNavNode node) => IsFromNode(node) ? To : From;

        private void ValidateSide(ConnectionSide side)
        {
            if (side != ConnectionSide.From && side != ConnectionSide.To)
                throw new ArgumentOutOfRangeException(nameof(side));
        }

        protected virtual void ValidateNode(INode node)
        {
            if (node.IsDisposed) throw new ArgumentException("The node is disposed.", nameof(node));
            GeoDependency.Validate(this, node);
        }

        protected virtual void ValidateSource(IReadOnlySegment source)
        {
            if (source == null || source.IsDisposed)
                throw new ArgumentException("A view must reference a live geometry segment.", nameof(source));
            GeoDependency.Validate(this, source);
        }

        private List<ISegmentView> ValidatePath(Navigation.Path path, INode from, INode to)
        {
            if (path == null || !ReferenceEquals(path.From, from))
                throw new InvalidOperationException("The pathfinder returned an invalid source.");

            var views = new List<ISegmentView>();
            var current = from;
            foreach (var arrow in path.Arrows)
            {
                if (arrow.Segment is not IReadOnlySegment source || arrow.To is not INode next)
                    throw new InvalidOperationException("The path must contain geometry segments and nodes.");
                ValidateSource(source);
                ValidateNode(next);
                var forward = ReferenceEquals(source.From, current) && ReferenceEquals(source.To, next);
                var backward = ReferenceEquals(source.To, current) && ReferenceEquals(source.From, next);
                if ((!forward && !backward) || ReferenceEquals(current, next))
                    throw new InvalidOperationException("The pathfinder returned a discontinuous path.");
                var direction = forward ? TraversalOptions.Forward : TraversalOptions.Backward;
                if ((source.TraversalOptions & direction) == 0)
                    throw new InvalidOperationException("The pathfinder returned a prohibited traversal.");
                views.Add(new StoredView(source, forward));
                current = next;
            }

            if (!ReferenceEquals(current, to))
                throw new InvalidOperationException("The pathfinder returned an unexpected destination.");
            return views;
        }

        // Views
        public bool TryGetTerminalSegment(Location location, out IReadOnlySegment segment,
            out Location terminalLocation, float? epsilon = null) =>
            TryGetTerminalSegment(location, -1, out segment, out terminalLocation, out _, epsilon);

        public bool TryGetTerminalSegment(Location location, int hintIndex, out IReadOnlySegment segment,
            out Location terminalLocation, out int index, float? epsilon = null)
        {
            ThrowIfDisposed();
            return TerminalPath.TryResolve(location, hintIndex, out segment, out terminalLocation, out index, epsilon);
        }

        public void Append(ISegmentView view, bool toTail = true)
        {
            ThrowIfNotEditable();
            if (view == null) throw new ArgumentNullException(nameof(view));
            var source = view.Source;
            ValidateSource(source);
            var views = new List<ISegmentView>(_views);
            var stored = new StoredView(source, view.IsForward);
            if (toTail) views.Add(stored);
            else views.Insert(0, stored);
            Replace(views, null, null, (int)(GeoEvents.Connect | GeoEvents.Shape));
        }

        public void Remove(IReadOnlySegment segment)
        {
            ThrowIfNotEditable();
            if (_views.Count == 0) return;
            var index = ReferenceEquals(_views[0].Source, segment) ? 0
                : ReferenceEquals(_views[_views.Count - 1].Source, segment) ? _views.Count - 1 : -1;
            if (index < 0) return;
            var views = new List<ISegmentView>(_views);
            views.RemoveAt(index);
            Replace(views, null, null, (int)(GeoEvents.Disconnect | GeoEvents.Shape));
        }

        private void Replace(List<ISegmentView> views, INode from, INode to, int events)
        {
            var sources = new Dictionary<IReadOnlySegment, int>(new ReferenceComparer<IReadOnlySegment>());
            double length = 0;
            foreach (var view in views)
            {
                sources.TryGetValue(view.Source, out var count);
                sources[view.Source] = count + 1;
                length += view.Source.Length;
            }

            var anchors = new HashSet<INode>(new ReferenceComparer<INode>());
            if (views.Count == 0)
            {
                if (from != null) anchors.Add(from);
                if (to != null) anchors.Add(to);
            }

            var addedSources = new List<IReadOnlySegment>();
            var addedAnchors = new List<INode>();
            try
            {
                foreach (var source in sources.Keys)
                {
                    if (_sources.ContainsKey(source)) continue;
                    var builder = source.EventHub.Connect(this);
                    addedSources.Add(source);
                    builder.OnUpdatedWhere(
                        flags => (flags & (int)(GeoEvents.AnyConnection | GeoEvents.Shape)) != 0,
                        UpdateShape).OnDisposing(Dispose);
                }

                foreach (var anchor in anchors)
                {
                    if (_anchors.Contains(anchor)) continue;
                    var builder = anchor.EventHub.Connect(_anchorListener);
                    addedAnchors.Add(anchor);
                    builder.OnDisposing(Dispose);
                }
            }
            catch
            {
                foreach (var source in addedSources) source.EventHub.Disconnect(this);
                foreach (var anchor in addedAnchors) anchor.EventHub.Disconnect(_anchorListener);
                throw;
            }

            foreach (var source in _sources.Keys)
                if (!sources.ContainsKey(source)) source.EventHub.Disconnect(this);
            foreach (var anchor in _anchors)
                if (!anchors.Contains(anchor)) anchor.EventHub.Disconnect(_anchorListener);

            _sources = sources;
            _anchors = anchors;
            _views.Clear();
            _views.AddRange(views);
            _from = views.Count == 0 ? from : null;
            _to = views.Count == 0 ? to : null;
            Length = (float)length;
            Notify(events);
        }

        private void UpdateShape()
        {
            double length = 0;
            foreach (var view in _views) length += view.Source.Length;
            Length = (float)length;
            Notify((int)GeoEvents.Shape);
        }

        // Lifetime
        public void ClearNodes() => Clear();
        public void Clear()
        {
            if (IsIsolated) return;
            GeoLock.ThrowIfLocked(this);

            Replace(new List<ISegmentView>(), null, null, (int)(GeoEvents.Disconnect | GeoEvents.Shape));
        }

        protected void Notify(int events)
        {
            if ((events & (int)(GeoEvents.AnyConnection | GeoEvents.Shape)) != 0) OnShapeChanged();
            if (!IsDisposed) _eventHub.Update(events);
        }

        // Before others hear of it, so that they do not read what was kept of the old shape.
        private protected virtual void OnShapeChanged() => _terminalPath = null;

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

            _disposeRequested = true;
            try { Clear(); }
            finally { _eventHub.Dispose(); }
        }

        public string FormatLogMessage(string message) => $"[Route] {message}";
    }
}
