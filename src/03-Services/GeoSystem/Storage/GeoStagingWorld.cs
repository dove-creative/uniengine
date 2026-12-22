using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Holds the entities of one file in memory, on their way into an ECS World or out of it. So everything can be
    /// checked before that world changes.
    /// </summary>
    internal class GeoStagingWorld : GeoAgencyBasic
    {
        // Front
        /// <summary>
        /// The entities in the order of their ids.
        /// </summary>
        public IReadOnlyList<KeyValuePair<ulong, GeoData>> Entities => All.OrderBy(each => each.Key).ToArray();

        // Internal
        private readonly IGeoEcsWorld _world;
        private readonly bool _readsExtras;


        // Content --------------------
        // Construction
        /// <summary>
        /// Stages for a world. On the way out of it, the entities also have the data there that user Kinds have.
        /// </summary>
        public GeoStagingWorld(IGeoEcsWorld world, bool readsExtras) => (_world, _readsExtras) = (world, readsExtras);

        // Data of user Kinds
        public override bool CanHaveExtra<T>(bool isBuffer) => _world.CanHaveExtra<T>(isBuffer);
        public override bool HasExtra(ulong id) => _readsExtras ? _world.HasExtra(id) : base.HasExtra(id);

        protected override bool TryReadExtra<T>(ulong id, bool isBuffer, out GeoList<T> values)
        {
            if (!_readsExtras) return base.TryReadExtra(id, isBuffer, out values);
            if (isBuffer) return _world.TryGetExtraBuffer(id, out values);

            var exists = _world.TryGetExtra<T>(id, out var value);
            values = exists ? new[] { value } : default(GeoList<T>);
            return exists;
        }
    }
}
