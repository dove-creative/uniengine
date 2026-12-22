using System;
using System.Collections.Generic;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Holds the entities of one file in memory, on their way into an ECS World or out of it. So everything can be
    /// checked before that world changes.
    /// </summary>
    internal class GeoStagingWorld : GeoAgency
    {
        // Front
        public override int Count => _entities.Count;
        public IReadOnlyDictionary<ulong, GeoData> Entities => _entities;

        // Internal
        private readonly SortedDictionary<ulong, GeoData> _entities = new();
        private readonly Dictionary<(ulong Id, Type Type, bool IsBuffer), Array> _extras = new();
        private readonly HashSet<ulong> _withExtras = new();
        private readonly IGeoEcsWorld _world;
        private readonly bool _readsExtras;


        // Content --------------------
        // Construction
        /// <summary>
        /// Stages for a world. On the way out of it, the entities also have the data there that user Kinds have.
        /// </summary>
        public GeoStagingWorld(IGeoEcsWorld world, bool readsExtras) => (_world, _readsExtras) = (world, readsExtras);

        // Entities
        public override bool TryGetKind(ulong id, out GeoEntity entity, out string kind)
        {
            var exists = _entities.TryGetValue(id, out var data);
            (entity, kind) = exists ? (data.Entity, data.Kind) : default;
            return exists;
        }

        public override bool TryGet<T>(ulong id, out T data)
        {
            data = _entities.TryGetValue(id, out var found) ? found as T : null;
            return data != null;
        }

        protected override void Write(ulong id, GeoData data, bool isNew) => _entities[id] = data;
        protected override void Remove(ulong id) => _entities.Remove(id);

        // Data of user Kinds
        public override bool CanHaveExtra<T>(bool isBuffer) => _world.CanHaveExtra<T>(isBuffer);
        public override bool HasExtra(ulong id) => _readsExtras ? _world.HasExtra(id) : _withExtras.Contains(id);

        protected override bool TryReadExtra<T>(ulong id, bool isBuffer, out GeoList<T> values)
        {
            values = default;
            if (_readsExtras && isBuffer) return _world.TryGetExtraBuffer(id, out values);
            if (_readsExtras)
            {
                var exists = _world.TryGetExtra<T>(id, out var value);
                if (exists) values = new[] { value };
                return exists;
            }

            if (!_extras.TryGetValue((id, typeof(T), isBuffer), out var items)) return false;
            values = (T[])items;
            return true;
        }

        protected override void WriteExtra<T>(ulong id, bool isBuffer, GeoList<T> values)
        {
            _extras[(id, typeof(T), isBuffer)] = values.AsSpan().ToArray();
            _withExtras.Add(id);
        }

        // Nobody looks for referrers or moves Tracers on the way.
        public override void CollectIds(GeoEntity entity, ICollection<ulong> ids, string kind = null)
        {
            foreach (var (id, data) in _entities)
                if (data.Entity == entity && (kind == null || data.Kind == kind)) ids.Add(id);
        }
        public override void CollectReferrers(
            ISet<ulong> ids, GeoReferences references, ICollection<ulong> referrers) =>
            throw new NotSupportedException();
        protected override void Move(Span<TracerMove> moves) => throw new NotSupportedException();
    }
}
