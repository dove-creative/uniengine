using System;
using System.Collections.Generic;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The values of one entity as an ECS World reads and writes them. References to other entities are their ids, and
    /// 0 points to none.
    /// </summary>
    public abstract record GeoData
    {
        public abstract GeoEntity Entity { get; }
        /// <summary>
        /// The exact type of the entity.
        /// </summary>
        public string Kind { get; init; }
        /// <summary>
        /// The entities that this one is made from. An id can be 0 where the entity points to none.
        /// </summary>
        internal virtual IEnumerable<ulong> Sources => Array.Empty<ulong>();
    }
}
