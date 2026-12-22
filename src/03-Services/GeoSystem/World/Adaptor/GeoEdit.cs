using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// A part of an ECS World as objects of the domain. They are edited as always, and Apply writes them back. The
    /// objects end with the edit.
    /// </summary>
    public class GeoEdit : IDisposable
    {
        // Front
        public GeoAdaptor Adaptor { get; }
        public bool IsOpen { get; private set; } = true;
        /// <summary>
        /// The objects that the edit made from entities, locked ones as well.
        /// </summary>
        public IReadOnlyCollection<object> Objects => _objects.Values;

        // Internal --------------------
        private IGeoEcsWorld World => Adaptor.World;
        private GeoScope _scope;

        // Objects
        private readonly Dictionary<ulong, object> _objects = new();
        private readonly Dictionary<object, ulong> _ids = new(ReferenceComparer.Instance);
        // Pins and clips, by the entity whose object needs them.
        private readonly Dictionary<ulong, List<object>> _parts = new();
        private readonly List<object> _created = new();
        private readonly GeoObjectReader _reader;

        // Changes
        private readonly HashSet<object> _included = new(ReferenceComparer.Instance);
        private readonly HashSet<object> _deleted = new(ReferenceComparer.Instance);
        // They stay when Apply fails, so that no id is lost to another try.
        private readonly Dictionary<object, ulong> _newIds = new(ReferenceComparer.Instance);
        private readonly Dictionary<ulong, ulong> _newEntries = new();


        // Content --------------------
        // Construction
        internal GeoEdit(GeoAdaptor adaptor)
        {
            Adaptor = adaptor;
            _scope = new GeoScope(adaptor);
            _reader = new GeoObjectReader(
                adaptor.World, GetOrCreate, segment => _scope.Entries.TryGetValue(segment, out var id) ? id : 0, Own);
        }

        // Objects
        public T Get<T>(ulong id) where T : class => TryGet<T>(id, out var target) ? target
            : throw new KeyNotFoundException($"The edit has no {typeof(T).Name} of the entity {id}.");
        public bool TryGet<T>(ulong id, out T target) where T : class
        {
            target = _objects.TryGetValue(id, out var found) ? found as T : null;
            return target != null;
        }
        public bool TryGetId(object target, out ulong id)
        {
            id = 0;
            return target != null && _ids.TryGetValue(target, out id);
        }

        // Scope --------------------
        /// <summary>
        /// Takes more entities into the edit, with all that change with them. A locked object can be edited from then
        /// on.
        /// </summary>
        public void Add(params ulong[] ids)
        {
            ThrowIfClosed();
            var previous = _scope;
            var scope = previous.Expand(ids);
            foreach (var id in scope.Written.Concat(scope.Read))
                if (World.TryGetKind(id, out _, out var kind)) Adaptor.GetConverter(kind);
            Reserve(scope);

            var count = _created.Count;
            _scope = scope;
            try
            {
                SetLocks(scope.Read.Concat(previous.Read), false);
                Build(previous);
            }
            catch
            {
                _scope = previous;
                RemoveObjects(count);
                World.CheckIn(this);
                Reserve(previous);
                throw;
            }
            finally
            {
                SetLocks(_scope.Read, true);
            }
        }

        private void Reserve(GeoScope scope) =>
            World.CheckOut(this, scope.GetReserved(scope.Written), scope.GetReserved(scope.Read));

        private void SetLocks(IEnumerable<ulong> ids, bool isLocked)
        {
            foreach (var id in ids)
            {
                if (_objects.TryGetValue(id, out var target)) Lock(target);
                if (_parts.TryGetValue(id, out var parts)) parts.ForEach(Lock);
            }

            void Lock(object target)
            {
                if (target is IGeoLockable lockable) lockable.IsLocked = isLocked;
            }
        }

        // Building --------------------
        private void Build(GeoScope previous)
        {
            // A Route follows every step of its Segments, and a Path or a Tracer needs them complete.
            var ids = _scope.Written.Concat(_scope.Read).Where(id => !_objects.ContainsKey(id))
                .ToLookup(id => World.TryGet<GeoData>(id, out var data)
                    && data is SegmentData { Views: not null } or PathData or TracerData);
            var known = new HashSet<ulong>(_objects.Keys);

            foreach (var id in ids[false]) GetOrCreate(id);
            Connect(id => !known.Contains(id), id => !known.Contains(id) || previous.Read.Contains(id));
            foreach (var id in ids[true]) GetOrCreate(id);
        }

        private object GetOrCreate(ulong id)
        {
            if (_objects.TryGetValue(id, out var target)) return target;
            if (!World.TryGetKind(id, out _, out var kind))
                throw new InvalidOperationException($"The world points to the entity {id}, which it does not have.");

            target = _reader.Create(Adaptor.GetConverter(kind), id);
            _objects.Add(id, target);
            _ids.Add(target, id);
            _created.Add(target);
            return target;
        }

        private void Own(ulong id, object part)
        {
            if (!_parts.TryGetValue(id, out var parts)) _parts.Add(id, parts = new List<object>());
            parts.Add(part);
            _created.Add(part);
        }

        // The order of its Segments decides which way a Node leads first, so they are connected in that order.
        private void Connect(Func<ulong, bool> isNew, Func<ulong, bool> isUnedited)
        {
            var segments = _objects.Where(each => each.Value is NavSegment && isNew(each.Key)).ToArray();
            var nodes = _objects.Where(each => each.Value is NavNode && isUnedited(each.Key)).ToArray();

            foreach (var (id, target) in nodes)
            {
                if (!World.TryGet<NodeData>(id, out var node)) continue;
                foreach (var segment in node.Segments)
                    if (isNew(segment) && _objects.TryGetValue(segment, out var found)) ConnectEnds(segment, found, id);

                var order = node.Segments.Select((segment, index) => (segment, index))
                    .ToDictionary(each => each.segment, each => each.index);
                ((NavNode)target).SortSegments(segment =>
                    _ids.TryGetValue(segment, out var known) && order.TryGetValue(known, out var index)
                        ? index : int.MaxValue);
            }

            // Whatever its Node does not know of.
            foreach (var (id, target) in segments) ConnectEnds(id, target, null);
        }

        private void ConnectEnds(ulong id, object target, ulong? node)
        {
            if (target is not NavSegment segment || !World.TryGet<SegmentData>(id, out var data)) return;

            if (data.From != 0 && segment.From == null && data.From == (node ?? data.From))
                segment.ConnectNode(ConnectionSide.From, (INavNode)GetOrCreate(data.From));
            if (data.To != 0 && segment.To == null && data.To == (node ?? data.To))
                segment.ConnectNode(ConnectionSide.To, (INavNode)GetOrCreate(data.To));
        }

        // Changes --------------------
        /// <summary>
        /// Writes an object as well that nothing else in the edit points to, such as a new Node without Segments.
        /// </summary>
        public void Include(object target)
        {
            ThrowIfClosed();
            if (target == null) throw new ArgumentNullException(nameof(target));
            Adaptor.GetConverter(target);

            _included.Add(target);
        }

        /// <summary>
        /// Ends an object, so that Apply deletes its entity. It is the same as to dispose it, for objects that cannot
        /// be disposed as well.
        /// </summary>
        public void Delete(object target)
        {
            ThrowIfClosed();
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (TryGetId(target, out var id) && !_scope.Written.Contains(id))
                throw new InvalidOperationException($"The entity {id} is only read by the edit. Add it first.");

            if (target is ILifecycleSubject subject) subject.Dispose();
            _deleted.Add(target);
        }

        private bool IsGone(object target) => _deleted.Contains(target) || Adaptor.GetConverter(target).IsGone(target);

        // Ending --------------------
        /// <summary>
        /// Writes everything back at once and ends the edit. When it fails, nothing is written and the edit stays
        /// open. An error of a listener or a disposal comes after everything is written, and the edit has ended then.
        /// </summary>
        /// <returns>The ids of the objects that were new.</returns>
        public IReadOnlyDictionary<object, ulong> Apply()
        {
            ThrowIfClosed();
            var created = new Dictionary<object, ulong>(ReferenceComparer.Instance);
            var batch = CreateBatch(created);

            using (World.BeginChange(this))
            {
                batch.Write();
                Close(created.Keys);
            }

            return created;
        }

        /// <summary>
        /// Ends the edit without writing anything.
        /// </summary>
        public void Cancel()
        {
            ThrowIfClosed();
            Close(_included);
        }

        public void Dispose()
        {
            if (IsOpen) Cancel();
        }

        private void Close(IEnumerable<object> added)
        {
            IsOpen = false;
            World.CheckIn(this);
            Adaptor.OnClosed(this);

            SetLocks(_scope.Read, false);
            _created.AddRange(added.Where(target => !_ids.ContainsKey(target)));
            RemoveObjects(0);
        }

        // The later an object was made, the more it depends on others, so the last one goes first.
        private void RemoveObjects(int start)
        {
            List<Exception> errors = null;
            for (int i = _created.Count - 1; i >= start; i--)
            {
                var target = _created[i];
                try { (target as IDisposable)?.Dispose(); }
                catch (Exception error) { (errors ??= new()).Add(error); }

                if (_ids.Remove(target, out var id)) _objects.Remove(id);
            }

            _created.RemoveRange(start, _created.Count - start);
            foreach (var id in _parts.Keys.Where(id => !_objects.ContainsKey(id)).ToArray()) _parts.Remove(id);
            if (errors != null) throw new AggregateException(errors);
        }

        // Writing --------------------
        private GeoBatch CreateBatch(Dictionary<object, ulong> created)
        {
            var batch = new GeoBatch(World);
            var pending = new Queue<(ulong Id, object Target)>();
            var writtenEntries = new HashSet<ulong>();
            var writer = new GeoObjectWriter(batch, GetId, GetEntry);

            foreach (var id in _scope.Written)
            {
                if (!_objects.TryGetValue(id, out var target)) continue;
                if (IsGone(target)) batch.Delete(id);
                else pending.Enqueue((id, target));
            }

            foreach (var target in _included)
                if (!_ids.ContainsKey(target) && !IsGone(target)) GetId(target);
            while (pending.Count > 0)
            {
                var (id, target) = pending.Dequeue();
                Adaptor.GetConverter(target).Write(writer, id, target);
            }

            DeleteEntries(batch, writtenEntries);
            batch.Complete(_scope.Written);
            return batch;

            // Whatever a written object points to belongs to the network, so a new one is written as well.
            ulong GetId(object target)
            {
                if (_ids.TryGetValue(target, out var known))
                    return !IsGone(target) ? known : throw new InvalidOperationException(
                        $"The {target.GetType().Name} of the entity {known} has ended but is still in use.");
                if (created.TryGetValue(target, out var id)) return id;

                if (IsGone(target))
                    throw new InvalidOperationException($"A {target.GetType().Name} has ended but is still in use.");
                if (Adaptor.BelongsToOther(this, target))
                    throw new InvalidOperationException($"The {target.GetType().Name} belongs to another edit.");

                if (!_newIds.TryGetValue(target, out id)) _newIds.Add(target, id = World.NewId());
                created.Add(target, id);
                pending.Enqueue((id, target));
                return id;
            }

            ulong GetEntry(ulong segment)
            {
                if (!_scope.Entries.TryGetValue(segment, out var id) && !_newEntries.TryGetValue(segment, out id))
                    _newEntries.Add(segment, id = World.NewId());
                writtenEntries.Add(id);
                return id;
            }
        }

        // An entry goes with its Segment, and a Shaper or a Handle goes with the last entry that used it, as an object
        // goes that nobody has any more.
        private void DeleteEntries(GeoBatch batch, HashSet<ulong> writtenEntries)
        {
            var unused = new HashSet<ulong>();
            foreach (var (segment, id) in _scope.Entries)
            {
                if (!_scope.Written.Contains(segment) || !World.TryGet<ShaperEntryData>(id, out var before)) continue;
                if (!writtenEntries.Contains(id)) batch.Delete(id);
                unused.UnionWith(before.Handles.Prepend(before.Shaper));
            }

            unused.RemoveWhere(id => batch.IsDeleted(id)
                || (_objects.TryGetValue(id, out var target) && _included.Contains(target)));
            foreach (var id in writtenEntries)
                if (batch.Find<ShaperEntryData>(id) is { } entry) unused.ExceptWith(entry.Sources);

            foreach (var id in Adaptor.FindReferrers(unused, GeoReferences.EntryShapers | GeoReferences.EntryHandles))
            {
                if (writtenEntries.Contains(id) || batch.Find(id) is not { } referrer) continue;
                unused.ExceptWith(Adaptor.GetSources(id, referrer));
            }

            foreach (var id in unused) batch.Delete(id);
        }

        private void ThrowIfClosed()
        {
            if (!IsOpen) throw new InvalidOperationException("The edit has ended.");
        }
    }
}
