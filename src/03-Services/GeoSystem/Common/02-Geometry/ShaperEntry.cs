using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// What a shaper has for a single segment: the values and handles that count for it alone. CreateEntry of the
    /// shaper makes one, and the segment that gets it takes its shape from then on.
    /// </summary>
    public class ShaperEntry<TPosition>
    {
        // Front
        /// <summary>
        /// The shaper that made the entry, which any number of entries can have in common.
        /// </summary>
        public IShaper<TPosition> Shaper { get; }
        public IDictionary<string, float> Values => _values;
        public IList<ControlHandle<TPosition>> Handles => _handles;

        // Internal
        private readonly EntryValues _values;
        private readonly HandleCollection _handles;
        // It listens for the segment, so nothing holds on to an entry that has none.
        private readonly HashSet<ControlHandle<TPosition>> _followedHandles = new(new HandleComparer());
        private IShapedSegment _segment;

        private class HandleComparer : IEqualityComparer<ControlHandle<TPosition>>
        {
            public bool Equals(ControlHandle<TPosition> x, ControlHandle<TPosition> y) => ReferenceEquals(x, y);
            public int GetHashCode(ControlHandle<TPosition> obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private class HandleCollection : Collection<ControlHandle<TPosition>>
        {
            private readonly ShaperEntry<TPosition> _entry;


            public HandleCollection(ShaperEntry<TPosition> entry) => _entry = entry;

            protected override void InsertItem(int index, ControlHandle<TPosition> item)
            {
                _entry.ThrowIfNotEditable();
                Validate(item);
                base.InsertItem(index, item);
                _entry.OnHandlesChanged();
            }

            protected override void SetItem(int index, ControlHandle<TPosition> item)
            {
                _entry.ThrowIfNotEditable();
                Validate(item);
                if (ReferenceEquals(this[index], item)) return;
                base.SetItem(index, item);
                _entry.OnHandlesChanged();
            }

            protected override void RemoveItem(int index)
            {
                _entry.ThrowIfNotEditable();
                base.RemoveItem(index);
                _entry.OnHandlesChanged();
            }

            protected override void ClearItems()
            {
                _entry.ThrowIfNotEditable();
                if (Count == 0) return;
                base.ClearItems();
                _entry.OnHandlesChanged();
            }

            private void Validate(ControlHandle<TPosition> handle)
            {
                if (handle == null) throw new ArgumentNullException(nameof(handle));
                if (handle.IsDisposed) throw new ArgumentException("The handle is disposed.", nameof(handle));
            }
        }


        // Content --------------------
        // Construction
        internal ShaperEntry(IShaper<TPosition> shaper)
        {
            Shaper = shaper ?? throw new ArgumentNullException(nameof(shaper));
            _values = new EntryValues(ThrowIfNotEditable, () => _segment?.OnInputsChanged());
            _handles = new HandleCollection(this);
        }

        // Segment
        /// <summary>
        /// Gives the entry to a segment, which hears of every change from then on.
        /// </summary>
        internal void Attach(IShapedSegment segment)
        {
            if (_segment != null)
                throw new InvalidOperationException("The entry belongs to another segment, and each needs its own.");

            if (Shaper is IEventSubject<int> subject)
                subject.EventHub.Connect(this)
                    .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, segment.OnShaperChanged)
                    .OnDisposing(segment.OnShaperChanged);
            _segment = segment;
            FollowHandles();
        }

        /// <summary>
        /// Takes the entry from its segment, so that another one can have it.
        /// </summary>
        internal void Detach()
        {
            if (Shaper is IEventSubject<int> subject) subject.EventHub.Disconnect(this);
            foreach (var handle in _followedHandles) handle.EventHub.Disconnect(this);
            _followedHandles.Clear();
            _segment = null;
        }

        private void ThrowIfNotEditable() => _segment?.ThrowIfInputsNotEditable();

        // Handles
        private void OnHandlesChanged()
        {
            if (_segment == null) return;
            FollowHandles();
            _segment.OnInputsChanged();
        }

        // The same handle can be there more than once. One that was disposed has nothing more to tell, and there is no
        // shape until it is taken out.
        private void FollowHandles()
        {
            foreach (var handle in _followedHandles.Except(_handles, _followedHandles.Comparer).ToArray())
            {
                handle.EventHub.Disconnect(this);
                _followedHandles.Remove(handle);
            }

            foreach (var handle in _handles)
            {
                if (handle.IsDisposed || !_followedHandles.Add(handle)) continue;
                handle.EventHub.Connect(this)
                    .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, _segment.OnInputsChanged)
                    .OnDisposing(_segment.OnInputsChanged);
            }
        }

        // Shape
        internal bool TryShape(TPosition from, TPosition to, ICollection<TPosition> positions)
        {
            if (_handles.Any(handle => handle.IsDisposed)) return false;

            var handles = _handles.Select(handle => handle.Position).ToArray();
            return Shaper.TryShape(from, to, _values, handles, positions);
        }

        // The entries of both parts are new ones with the same values, which no segment has yet.
        internal bool TrySplit(
            TPosition from,
            TPosition to,
            float distance,
            Func<TPosition, ControlHandle<TPosition>> createHandle,
            out TPosition place,
            out ShaperEntry<TPosition> front,
            out ShaperEntry<TPosition> back)
        {
            (front, back) = (null, null);
            var handles = _handles.Select(handle => handle.Position).ToArray();
            if (!Shaper.TrySplit(
                from, to, _values, handles, distance, out place, out var frontHandles, out var backHandles))
            {
                return false;
            }

            (front, back) = (CreatePart(frontHandles), CreatePart(backHandles));
            return true;

            ShaperEntry<TPosition> CreatePart(IReadOnlyList<TPosition> positions)
            {
                var part = new ShaperEntry<TPosition>(Shaper);
                foreach (var (name, value) in _values) part._values[name] = value;
                foreach (var position in positions) part._handles.Add(createHandle(position));
                return part;
            }
        }
    }
}
