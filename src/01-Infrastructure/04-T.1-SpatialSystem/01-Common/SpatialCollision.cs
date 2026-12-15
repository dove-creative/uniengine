using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public enum CollisionPhase { Enter, Stay, Exit }

    internal sealed class SpatialSubjectComparer : IEqualityComparer<object>
    {
        public static SpatialSubjectComparer Instance { get; } = new();
        public new bool Equals(object first, object second) => ReferenceEquals(first, second);
        public int GetHashCode(object value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }

    internal static class SpatialFilter
    {
        public static bool Allows(uint layers, uint masks, uint otherLayers, uint otherMasks) =>
            (layers & otherMasks) != 0 && (otherLayers & masks) != 0;
    }

}
