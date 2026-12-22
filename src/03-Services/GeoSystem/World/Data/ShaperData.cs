using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The inputs of a Shaper that count for all of its Segments. Its Kind decides which names there are.
    /// </summary>
    public record ShaperData : GeoData
    {
        public override GeoEntity Entity => GeoEntity.Shaper;
        public GeoList<(string Name, ulong Id)> References { get; init; }
        public GeoList<(string Name, float Value)> Values { get; init; }
        internal override IEnumerable<ulong> Sources => References.Select(reference => reference.Id);
    }
}
