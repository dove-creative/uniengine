using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Takes what the converters read from the objects. Nothing of it is in the world before all of them are done.
    /// </summary>
    public class GeoObjectWriter
    {
        // Front
        public IGeoEcsWorld World { get; }

        // Internal
        private readonly GeoBatch _batch;
        private readonly Func<object, ulong> _getId;
        private readonly Func<ulong, ulong> _getEntry;


        // Content
        internal GeoObjectWriter(GeoBatch batch, Func<object, ulong> getId, Func<ulong, ulong> getEntry) =>
            (World, _batch, _getId, _getEntry) = (batch.World, batch, getId, getEntry);

        /// <summary>
        /// The id of an object that another one points to, or 0 for null. An object that is new becomes an entity.
        /// </summary>
        public ulong GetId(object target) => target == null ? 0 : _getId(target);
        public GeoList<ulong> GetIds(IEnumerable<object> targets) => targets.Select(GetId).ToArray();

        public void Set(ulong id, GeoData data) => _batch.Set(id, data);

        /// <summary>
        /// Writes the inputs that the Shaper of a Segment has for it.
        /// </summary>
        public void SetEntry(
            ulong segment,
            object shaper,
            IEnumerable<KeyValuePair<string, float>> values,
            IEnumerable<object> handles) =>
            Set(_getEntry(segment), new ShaperEntryData
            {
                Kind = GeoKinds.ShaperEntry,
                Shaper = GetId(shaper),
                Segment = segment,
                Values = GeoList.OfNamed(values),
                Handles = GetIds(handles),
            });

        // Data of user Kinds
        public void SetExtra<T>(ulong id, T value) where T : unmanaged
        {
            ThrowIfUnsupported<T>(false);
            _batch.AddExtra(world => world.SetExtra(id, value));
        }
        public void SetExtraBuffer<T>(ulong id, IEnumerable<T> values) where T : unmanaged
        {
            ThrowIfUnsupported<T>(true);
            var written = values.ToArray();
            _batch.AddExtra(world => world.SetExtraBuffer<T>(id, written));
        }

        // Before anything is written, so that the world never gets half of an edit.
        private void ThrowIfUnsupported<T>(bool isBuffer) where T : unmanaged
        {
            if (!World.CanHaveExtra<T>(isBuffer))
                throw new NotSupportedException($"The world has no component for data of the type {typeof(T).Name}.");
        }
    }
}
