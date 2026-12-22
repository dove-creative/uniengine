using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The inputs of a Shaper for a single Segment, which has one entry at most. Without one it is straight.
    /// </summary>
    public record ShaperEntryData : GeoData
    {
        public override GeoEntity Entity => GeoEntity.ShaperEntry;
        public ulong Shaper { get; init; }
        public ulong Segment { get; init; }
        public GeoList<(string Name, float Value)> Values { get; init; }
        public GeoList<ulong> Handles { get; init; }
        /// <summary>
        /// The entry is made for its Segment and not from it.
        /// </summary>
        internal override IEnumerable<ulong> Sources => Handles.Prepend(Shaper);
    }
}
