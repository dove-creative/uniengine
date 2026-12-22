using System;
using System.Collections.Generic;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Gives a converter the other objects that its object needs.
    /// </summary>
    public class GeoObjectReader
    {
        // Front
        public IGeoEcsWorld World { get; }

        // Internal
        private readonly Func<ulong, object> _get;
        private readonly Func<ulong, ulong> _getEntry;
        private readonly Stack<ulong> _creating = new();
        private readonly Action<ulong, object> _own;


        // Content
        internal GeoObjectReader(
            IGeoEcsWorld world, Func<ulong, object> get, Func<ulong, ulong> getEntry, Action<ulong, object> own) =>
            (World, _get, _getEntry, _own) = (world, get, getEntry, own);

        /// <summary>
        /// The object of another entity, or null for the id 0.
        /// </summary>
        public T Get<T>(ulong id) where T : class => id == 0 ? null
            : _get(id) as T
                ?? throw new InvalidOperationException($"Entity {id} is no {typeof(T).Name}.");

        /// <summary>
        /// Keeps an object without an entity of its own, such as a pin, together with the one that is being made. It
        /// is locked with it, and disposed when the edit ends.
        /// </summary>
        public T Own<T>(T part) where T : class
        {
            _own(_creating.Peek(), part ?? throw new ArgumentNullException(nameof(part)));
            return part;
        }

        /// <summary>
        /// The inputs that the Shaper of a Segment has for it.
        /// </summary>
        public bool TryGetEntry(ulong segment, out ShaperEntryData entry) =>
            World.TryGet(_getEntry(segment), out entry);

        internal object Create(GeoConverter converter, ulong id)
        {
            if (_creating.Contains(id)) throw new InvalidOperationException($"Entity {id} depends on itself.");

            _creating.Push(id);
            try { return converter.Create(this, id); }
            finally { _creating.Pop(); }
        }
    }
}
