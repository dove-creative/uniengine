using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    internal class SelectionListeners<T> where T : Delegate
    {
        private class Entry
        {
            public T Callback;
        }
        private readonly List<Entry> _entries = new();


        public void Add(T handler)
        {
            if (handler == null) return;
            foreach (T callback in handler.GetInvocationList()) _entries.Add(new Entry { Callback = callback });
        }

        public void Remove(T handler)
        {
            if (handler == null) return;
            var callbacks = handler.GetInvocationList();
            for (var start = _entries.Count - callbacks.Length; start >= 0; start--)
            {
                var matches = true;
                for (var i = 0; i < callbacks.Length; i++)
                    if (!_entries[start + i].Callback.Equals(callbacks[i])) { matches = false; break; }
                if (!matches) continue;
                for (var i = 0; i < callbacks.Length; i++) _entries[start + i].Callback = null;
                _entries.RemoveRange(start, callbacks.Length);
                return;
            }
        }

        public void Invoke(Action<T> invoke)
        {
            using var scope = SpatialDispatch.Enter();
            foreach (var entry in _entries.ToArray())
            {
                var callback = entry.Callback;
                if (callback == null) continue;
                try { invoke(callback); }
                catch (Exception exception)
                {
                    entry.Callback = null;
                    _entries.Remove(entry);
                    SpatialDispatch.Report(exception);
                }
            }
        }

        public void Clear()
        {
            foreach (var entry in _entries) entry.Callback = null;
            _entries.Clear();
        }
    }
}
