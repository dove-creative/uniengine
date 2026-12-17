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
