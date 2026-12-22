namespace BlackThunder.GeoSystem.Geometry
{
    public static class ShaperExtensions
    {
        /// <summary>
        /// Makes the inputs that the shaper takes from a single segment. Each segment needs an entry of its own.
        /// </summary>
        public static ShaperEntry<TPosition> CreateEntry<TPosition>(this IShaper<TPosition> shaper) => new(shaper);
    }
}
