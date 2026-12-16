using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public sealed class QueryManager<TPosition>
    {
        public CollisionSpace<TPosition> Space { get; }
        public IReadOnlyDictionary<string, SpatialQuery<TPosition>> Queries => _queries;
        internal bool IsUpdating { get; private set; }
        private readonly Dictionary<string, SpatialQuery<TPosition>> _queries = new();
        private SpatialQuery<TPosition>[] _snapshot;


        internal QueryManager(CollisionSpace<TPosition> space) => Space = space;

        public bool TryFind(string name, out SpatialQuery<TPosition> query) => _queries.TryGetValue(name, out query);

        public void Update()
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            if (Space.IsUpdating || IsUpdating) throw new InvalidOperationException("A query update cannot be nested.");
            IsUpdating = true;
            try
            {
                // A callback raised by the engine may create or dispose queries.
                _snapshot ??= _queries.Values.ToArray();
                foreach (var query in _snapshot)
                    if (!query.IsDisposed && query.Enabled) query.Refresh();
            }
            catch
            {
                // Do not expose a mix of previous and partially refreshed results.
                foreach (var query in _queries.Values) query.ClearHits();
                throw;
            }
            finally { IsUpdating = false; }
        }

        internal void Add(string name, SpatialQuery<TPosition> query)
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            if (name == null) throw new ArgumentNullException(nameof(name));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A query needs a name.", nameof(name));
            if (!_queries.TryAdd(name, query))
                throw new InvalidOperationException($"A query named '{name}' already exists in this space.");
            _snapshot = null;
        }

        // Only this dictionary knows the names, so the entry is found by its query.
        internal void Remove(SpatialQuery<TPosition> query)
        {
            foreach (var entry in _queries)
            {
                if (!ReferenceEquals(entry.Value, query)) continue;

                _queries.Remove(entry.Key);
                _snapshot = null;
                return;
            }
        }

        internal void DisposeAll()
        {
            foreach (var query in _queries.Values.ToArray()) query.Dispose();
        }
    }
}
