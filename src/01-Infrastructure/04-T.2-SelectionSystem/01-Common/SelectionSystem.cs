using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    public enum SelectType { Clean, Additional, Subtractive }

    public class SelectionChange
    {
        public IReadOnlyList<ColliderHandle> Selections { get; }
        public IReadOnlyList<ColliderHandle> Added { get; }
        public IReadOnlyList<ColliderHandle> Removed { get; }


        internal SelectionChange(IReadOnlyList<ColliderHandle> selections,
            IReadOnlyList<ColliderHandle> added, IReadOnlyList<ColliderHandle> removed) =>
            (Selections, Added, Removed) = (selections, added, removed);
    }

    public class SelectionSystem : IDisposable
    {
        // Front
        public IReadOnlyList<ColliderHandle> Selections => _selections;
        public bool IsDisposed { get; private set; }

        // Control
        public event Action<SelectionChange> Changed
        {
            add { ThrowIfDisposed(); _changed.Add(value); }
            remove => _changed.Remove(value);
        }

        // Internal
        private IReadOnlyList<ColliderHandle> _selections = Array.Empty<ColliderHandle>();
        private readonly Dictionary<ColliderHandle, Action> _subscriptions = new(ColliderHandleComparer.Instance);
        private readonly Queue<SelectionChange> _notifications = new();
        private readonly SelectionListeners<Action<SelectionChange>> _changed = new();
        private readonly HashSet<IDisposable> _queries = new();
        private bool _notifying;


        // Content
        public IRay<TPosition> CreateRay<TPosition>(CollisionSpace<TPosition> space, TPosition origin,
            TPosition direction, float maxDistance = float.PositiveInfinity, SpatialQueryFilter? filter = null)
        {
            var ray = new Ray<TPosition>(origin, direction, maxDistance, filter);
            RegisterQuery(space, ray);
            return ray;
        }

        public IPointer<TPosition> CreatePointer<TPosition>(CollisionSpace<TPosition> space,
            Func<Vector2, ScreenRayProjection?> project, SpatialQueryFilter? filter = null)
        {
            var pointer = new Pointer<TPosition>(project, filter);
            RegisterQuery(space, pointer);
            return pointer;
        }

        public void RegisterQuery<TPosition>(CollisionSpace<TPosition> space, ISpatialQuery<TPosition> query)
        {
            ThrowIfDisposed();
            if (space == null) throw new ArgumentNullException(nameof(space));
            var target = SpatialQuery<TPosition>.From(query, nameof(query));
            target.RegisterOwned(space.RayManager, ForgetQuery);
            _queries.Add(target);
        }

        private void ForgetQuery(IDisposable query) => _queries.Remove(query);

        public bool ReleaseQuery<TPosition>(ISpatialQuery<TPosition> query)
        {
            ThrowIfDisposed();
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (!_queries.Contains(query)) return false;
            query.Dispose();
            return true;
        }

        public void Select(IEnumerable<ColliderHandle> candidates, SelectType type = SelectType.Clean)
        {
            ThrowIfDisposed();
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (type < SelectType.Clean || type > SelectType.Subtractive)
                throw new ArgumentOutOfRangeException(nameof(type));

            // Consume the input before changing state, including when it enumerates the current selection.
            var incoming = new HashSet<ColliderHandle>(ColliderHandleComparer.Instance);
            var ordered = new List<ColliderHandle>();
            foreach (var handle in candidates)
                if (handle != null && !handle.IsBoundary && handle.IsValid && incoming.Add(handle)) ordered.Add(handle);
            ThrowIfDisposed();

            var desired = new List<ColliderHandle>();
            if (type != SelectType.Clean)
                foreach (var handle in _selections)
                    if (handle.IsValid && (type != SelectType.Subtractive || !incoming.Contains(handle)))
                        desired.Add(handle);
            if (type != SelectType.Subtractive)
            {
                var seen = new HashSet<ColliderHandle>(desired, ColliderHandleComparer.Instance);
                foreach (var handle in ordered)
                    if (handle.IsValid && seen.Add(handle)) desired.Add(handle);
            }
            Publish(Replace(desired));
        }

        public void Clear() => Select(Array.Empty<ColliderHandle>());

        private SelectionChange Replace(List<ColliderHandle> desired)
        {
            var wanted = new HashSet<ColliderHandle>(desired, ColliderHandleComparer.Instance);
            var added = new List<ColliderHandle>();
            var removed = new List<ColliderHandle>();
            foreach (var previous in _selections)
            {
                if (wanted.Contains(previous)) continue;
                _subscriptions[previous]();
                _subscriptions.Remove(previous);
                removed.Add(previous);
            }
            foreach (var handle in desired)
            {
                if (_subscriptions.ContainsKey(handle)) continue;
                _subscriptions.Add(handle, handle.ConnectLifetime(() => RemoveDisposed(handle)));
                added.Add(handle);
            }
            if (added.Count == 0 && removed.Count == 0) return null;
            _selections = desired.AsReadOnly();
            return new SelectionChange(_selections, added.AsReadOnly(), removed.AsReadOnly());
        }

        private Action RemoveDisposed(ColliderHandle handle)
        {
            if (IsDisposed || !_subscriptions.ContainsKey(handle)) return null;
            var remaining = new List<ColliderHandle>();
            foreach (var selected in _selections)
                if (!ReferenceEquals(selected, handle)) remaining.Add(selected);
            var change = Replace(remaining);
            return () => Publish(change);
        }

        private void Publish(SelectionChange change)
        {
            if (IsDisposed || change == null) return;
            _notifications.Enqueue(change);
            if (_notifying) return;
            _notifying = true;
            try
            {
                while (_notifications.Count != 0)
                {
                    var notification = _notifications.Dequeue();
                    _changed.Invoke(handler => handler(notification));
                }
            }
            finally
            {
                _notifying = false;
                _notifications.Clear();
            }
        }

        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(SelectionSystem));
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            foreach (var query in new List<IDisposable>(_queries)) query.Dispose();
            _changed.Clear();
            _notifications.Clear();
            foreach (var disconnect in _subscriptions.Values) disconnect();
            _subscriptions.Clear();
            _selections = Array.Empty<ColliderHandle>();
        }
    }
}
