using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public sealed class RayManager<TPosition>
    {
        public CollisionSpace<TPosition> Space { get; }
        public IReadOnlyList<ISpatialQuery<TPosition>> Queries { get; }
        internal bool IsUpdating { get; private set; }
        private readonly List<SpatialQuery<TPosition>> _queries = new();
        private SpatialQuery<TPosition>[] _snapshot;


        internal RayManager(CollisionSpace<TPosition> space)
        {
            Space = space;
            Queries = _queries.AsReadOnly();
        }

        public void Register(ISpatialQuery<TPosition> query)
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            var target = SpatialQuery<TPosition>.From(query, nameof(query));
            if (target.IsDisposed) throw new ObjectDisposedException(nameof(query));
            if (target.Manager != null) throw new InvalidOperationException("The query is already registered.");
            if (target is Pointer<TPosition> && !Space.SupportsScreenRays)
                throw new NotSupportedException("This agency does not support projected screen rays.");
            _queries.Add(target);
            _snapshot = null;
            target.Attach(this);
        }

        public bool Unregister(ISpatialQuery<TPosition> query)
        {
            var target = SpatialQuery<TPosition>.From(query, nameof(query));
            if (target.Manager != this) return false;
            _queries.Remove(target);
            _snapshot = null;
            target.Attach(null);
            return true;
        }

        public void Update()
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            if (Space.IsUpdating || IsUpdating) throw new InvalidOperationException("A ray update cannot be nested.");
            IsUpdating = true;
            try
            {
                // A projection callback may change the registration list.
                _snapshot ??= _queries.ToArray();
                foreach (var query in _snapshot)
                    if (query.Manager == this && query.Enabled) query.Refresh(this);
            }
            catch
            {
                // Do not expose a mix of previous and partially refreshed results.
                foreach (var query in _queries) query.ClearResults();
                throw;
            }
            finally { IsUpdating = false; }
        }

        internal void DetachAll()
        {
            foreach (var query in _queries) query.Attach(null);
            _queries.Clear();
            _snapshot = null;
        }
    }
}
