using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The part of an ECS World that is the same for every engine: ids, reservations and the main event hub. An agency
    /// of an engine keeps the entities themselves.
    /// </summary>
    public abstract class GeoAgency : IGeoEcsWorld
    {
        // Front
        public Guid Id { get; private set; } = Guid.NewGuid();
        public ulong NextId { get; private set; } = 1;
        public abstract int Count { get; }

        // Property
        public IEventHub<GeoWorldChange> EventHub => _eventHub;
        public bool IsDisposed { get; private set; }

        // Internal --------------------
        private readonly EventHub<GeoWorldChange> _eventHub;

        // Changes
        private readonly Dictionary<ulong, ChangeKind> _changes = new();
        private readonly Queue<GeoWorldChange> _unpublished = new();
        private bool _isPublishing;
        private int _changeDepth;
        private object _writer;

        // Edits
        private readonly Dictionary<ulong, object> _writers = new();
        private readonly Dictionary<ulong, List<object>> _readers = new();

        private enum ChangeKind { Created, Changed, Deleted }

        private class ChangeScope : IDisposable
        {
            private GeoAgency _agency;
            private readonly object _previousWriter;


            public ChangeScope(GeoAgency agency, object writer)
            {
                (_agency, _previousWriter) = (agency, agency._writer);
                agency._changeDepth++;
                agency._writer = writer ?? agency._writer;
            }

            public void Dispose()
            {
                var agency = _agency;
                if (agency == null) return;

                _agency = null;
                agency._writer = _previousWriter;
                agency._changeDepth--;
                if (agency._changeDepth == 0) agency.Publish();
            }
        }


        // Content --------------------
        // Construction
        protected GeoAgency() => _eventHub = new EventHub<GeoWorldChange>(this);

        // Identity
        public ulong NewId()
        {
            ThrowIfDisposed();
            if (NextId == ulong.MaxValue) throw new InvalidOperationException("The world has no more ids.");

            return NextId++;
        }

        public void Restore(Guid id, ulong nextId)
        {
            ThrowIfDisposed();
            if (nextId == 0) throw new ArgumentOutOfRangeException(nameof(nextId));
            if (Count != 0 || _writers.Count != 0)
                throw new InvalidOperationException("Only an empty world can become another one.");

            (Id, NextId) = (id, nextId);
        }

        // Entities
        public abstract bool TryGetKind(ulong id, out GeoEntity entity, out string kind);
        public abstract bool TryGet<T>(ulong id, out T data) where T : GeoData;
        public abstract void CollectIds(GeoEntity entity, ICollection<ulong> ids, string kind = null);
        public abstract void CollectReferrers(
            ISet<ulong> ids, GeoReferences references, ICollection<ulong> referrers);

        public void Set(ulong id, GeoData data)
        {
            ThrowIfDisposed();
            if (id == 0 || id == ulong.MaxValue) throw new ArgumentOutOfRangeException(nameof(id));
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrEmpty(data.Kind)) throw new ArgumentException("An entity needs a Kind.", nameof(data));

            var exists = TryGetKind(id, out var entity, out _);
            if (exists && entity != data.Entity)
                throw new ArgumentException($"Entity {id} is a {entity} and not a {data.Entity}.", nameof(data));
            if (exists && TryGet<GeoData>(id, out var current) && current.Equals(data)) return;

            ThrowIfReserved(id);
            Change(id, exists ? ChangeKind.Changed : ChangeKind.Created, () => Write(id, data, !exists));
            if (id >= NextId) NextId = id + 1;
        }

        public bool Delete(ulong id)
        {
            ThrowIfDisposed();
            if (!TryGetKind(id, out _, out _)) return false;

            ThrowIfReserved(id);
            Change(id, ChangeKind.Deleted, () => Remove(id));
            return true;
        }

        /// <summary>
        /// Puts the values of an entity in place of all that it has. Extra data stays.
        /// </summary>
        protected abstract void Write(ulong id, GeoData data, bool isNew);
        protected abstract void Remove(ulong id);

        // Data of user Kinds
        public virtual bool CanHaveExtra<T>(bool isBuffer) where T : unmanaged => true;
        public abstract bool HasExtra(ulong id);

        public bool TryGetExtra<T>(ulong id, out T value) where T : unmanaged
        {
            var exists = TryReadExtra<T>(id, false, out var values) && values.Count > 0;
            value = exists ? values[0] : default;
            return exists;
        }

        public bool TryGetExtraBuffer<T>(ulong id, out GeoList<T> values) where T : unmanaged =>
            TryReadExtra(id, true, out values);

        public void SetExtra<T>(ulong id, in T value) where T : unmanaged =>
            SetExtra(id, false, (ReadOnlySpan<T>)new[] { value });

        public void SetExtraBuffer<T>(ulong id, ReadOnlySpan<T> values) where T : unmanaged =>
            SetExtra(id, true, values);

        private void SetExtra<T>(ulong id, bool isBuffer, ReadOnlySpan<T> values) where T : unmanaged
        {
            ThrowIfDisposed();
            if (!CanHaveExtra<T>(isBuffer))
                throw new NotSupportedException($"The world has no component for data of the type {typeof(T).Name}.");
            if (!TryGetKind(id, out _, out _)) throw new ArgumentException($"There is no entity {id}.", nameof(id));
            if (TryReadExtra<T>(id, isBuffer, out var current)
                && MemoryMarshal.AsBytes(current.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(values))) return;

            ThrowIfReserved(id);
            GeoList<T> written = values.ToArray();
            Change(id, ChangeKind.Changed, () => WriteExtra(id, isBuffer, written));
        }

        /// <summary>
        /// Reads extra data. A single value and a buffer of the same type are two things.
        /// </summary>
        protected abstract bool TryReadExtra<T>(ulong id, bool isBuffer, out GeoList<T> values) where T : unmanaged;
        protected abstract void WriteExtra<T>(ulong id, bool isBuffer, GeoList<T> values) where T : unmanaged;

        // Tracers
        public void MoveTracers(Span<TracerMove> moves)
        {
            ThrowIfDisposed();
            foreach (var move in moves)
                if (!Location.IsFinite(move.Distance) || move.Distance < 0f)
                    throw new ArgumentOutOfRangeException(nameof(moves), "A Tracer cannot go such a distance.");

            Move(moves);
        }

        /// <summary>
        /// Moves the Tracers, once it is sure that all of them exist. One that is checked out has to stay where it is.
        /// </summary>
        protected abstract void Move(Span<TracerMove> moves);
        protected ArgumentException CreateNoTracerException(ulong id) => new($"There is no Tracer {id}.");

        // Changes
        public IDisposable BeginChange(object owner = null)
        {
            ThrowIfDisposed();
            return new ChangeScope(this, owner);
        }

        private void Change(ulong id, ChangeKind kind, Action write)
        {
            using var scope = BeginChange();
            write();

            if (!_changes.TryGetValue(id, out var previous)) _changes.Add(id, kind);
            else if (kind == ChangeKind.Created) _changes[id] = ChangeKind.Changed;
            else if (kind == ChangeKind.Deleted && previous == ChangeKind.Created) _changes.Remove(id);
            else if (kind == ChangeKind.Deleted) _changes[id] = kind;
        }

        // A listener can change the world again, which is told of after the current change.
        private void Publish()
        {
            if (_changes.Count == 0 || IsDisposed) return;

            _unpublished.Enqueue(new GeoWorldChange(
                Collect(ChangeKind.Created), Collect(ChangeKind.Changed), Collect(ChangeKind.Deleted)));
            _changes.Clear();
            if (_isPublishing) return;

            _isPublishing = true;
            try
            {
                while (!IsDisposed && _unpublished.Count > 0) _eventHub.Update(_unpublished.Dequeue());
            }
            finally
            {
                _isPublishing = false;
            }

            IReadOnlyList<ulong> Collect(ChangeKind kind) =>
                _changes.Where(each => each.Value == kind).Select(each => each.Key).OrderBy(id => id).ToArray();
        }

        // Edits
        public bool IsCheckedOut(ulong id) => _writers.ContainsKey(id);
        protected bool HasCheckedOut => _writers.Count > 0;

        public void CheckOut(object owner, IReadOnlyCollection<ulong> written, IReadOnlyCollection<ulong> read)
        {
            ThrowIfDisposed();
            if (owner == null) throw new ArgumentNullException(nameof(owner));

            foreach (var id in written)
                if (IsWrittenByOther(id, owner) || IsReadByOther(id, owner)) throw CreateReservedException(id);
            foreach (var id in read)
                if (IsWrittenByOther(id, owner)) throw CreateReservedException(id);

            foreach (var id in written)
            {
                _writers[id] = owner;
                _readers.Remove(id);
            }

            foreach (var id in read)
            {
                if (_writers.ContainsKey(id)) continue;
                if (!_readers.TryGetValue(id, out var readers)) _readers.Add(id, readers = new List<object>());
                if (!readers.Contains(owner)) readers.Add(owner);
            }
        }

        public void CheckIn(object owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));

            foreach (var id in _writers.Where(each => ReferenceEquals(each.Value, owner))
                .Select(each => each.Key).ToArray())
                _writers.Remove(id);

            foreach (var (id, readers) in _readers.ToArray())
                if (readers.Remove(owner) && readers.Count == 0) _readers.Remove(id);
        }

        private bool IsWrittenByOther(ulong id, object owner) =>
            _writers.TryGetValue(id, out var writer) && !ReferenceEquals(writer, owner);

        private bool IsReadByOther(ulong id, object owner) =>
            _readers.TryGetValue(id, out var readers) && readers.Any(reader => !ReferenceEquals(reader, owner));

        private void ThrowIfReserved(ulong id)
        {
            if (IsWrittenByOther(id, _writer) || IsReadByOther(id, _writer)) throw CreateReservedException(id);
        }

        private InvalidOperationException CreateReservedException(ulong id) =>
            new($"Entity {id} is reserved for another open edit.");

        // Lifetime
        protected void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
        }

        protected virtual void OnDisposing() { }

        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            try { OnDisposing(); }
            finally { _eventHub.Dispose(); }
        }
    }
}
