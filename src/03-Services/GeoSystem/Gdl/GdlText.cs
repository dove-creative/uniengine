using System.Collections.Generic;

namespace BlackThunder.GeoSystem.Gdl
{
    // Writes the parts of sentences.
    internal static class GdlText
    {
        public static string Write(IEnumerable<GdlTerm> terms) => string.Join(", ", terms);
    }
}
