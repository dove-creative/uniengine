using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.LineCraft
{
    // Things that end together, the last one first.
    internal class Scope : IDisposable
    {
        // Internal
        private readonly List<IDisposable> _items = new();


        // Content
        public void Add(IDisposable item) => _items.Add(item);

        public void Dispose()
        {
            while (_items.Count > 0)
            {
                var item = _items[_items.Count - 1];
                _items.RemoveAt(_items.Count - 1);
                item.Dispose();
            }
        }
    }

    // Keeps an item for each key, together with everything else that was made for it.
    internal class ScopeMap<TKey, TItem> : IDisposable
    {
        // Front
        public TItem this[TKey key] => _items[key].Item;

        // Internal
        private readonly Func<TKey, TItem> _make;
        private readonly Action<Scope, Action> _makeIn;
        private readonly Dictionary<TKey, (TItem Item, Scope Scope)> _items = new();


        // Content
        public ScopeMap(Func<TKey, TItem> make, Action<Scope, Action> makeIn) => (_make, _makeIn) = (make, makeIn);

        public void Update(IReadOnlyCollection<TKey> keys)
        {
            foreach (var key in _items.Keys.Except(keys).ToArray())
            {
                var scope = _items[key].Scope;
                _items.Remove(key);
                scope.Dispose();
            }

            foreach (var key in keys.Where(key => !_items.ContainsKey(key)))
            {
                var (item, scope) = (default(TItem), new Scope());
                _makeIn(scope, () => item = _make(key));
                _items.Add(key, (item, scope));
            }
        }

        public void Dispose() => Update(Array.Empty<TKey>());
    }

    // Keeps a scope for each point of a line.
    internal class PointLoop : IDisposable
    {
        // Internal
        private readonly Line _line;
        private readonly Action<Point> _action;
        private readonly Action<Scope, Action> _makeIn;
        private readonly Dictionary<Point, Scope> _scopes = new();
        private bool _isUpdating;
        private bool _isDisposed;


        // Content
        public PointLoop(Line line, Action<Point> action, Action<Scope, Action> makeIn)
        {
            (_line, _action, _makeIn) = (line, action, makeIn);
            line.EventHub.Connect(this).OnUpdatedWhen(LineEvents.Points, Update).OnDisposing(Dispose);
        }

        // The code can change the points of the line once more, so each round looks for what is left.
        public void Update()
        {
            if (_isUpdating) return;
            _isUpdating = true;

            try
            {
                while (!_isDisposed && TryFindChange(out var point))
                {
                    if (_scopes.TryGetValue(point, out var scope))
                    {
                        _scopes.Remove(point);
                        scope.Dispose();
                        continue;
                    }

                    _scopes.Add(point, new Scope());
                    _makeIn(_scopes[point], () => _action(point));
                }
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private bool TryFindChange(out Point point)
        {
            point = _scopes.Keys.FirstOrDefault(each => !each.IsActive)
                ?? _line.Points.FirstOrDefault(each => !_scopes.ContainsKey(each));
            return point != null;
        }

        public void Dispose()
        {
            if (_isDisposed) return;

            _isDisposed = true;
            _line.EventHub.Disconnect(this);
            foreach (var scope in _scopes.Values) scope.Dispose();
            _scopes.Clear();
        }
    }
}
