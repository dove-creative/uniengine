using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace BlackThunder.GeoSystem.World
{
    internal class ReferenceComparer : IEqualityComparer<object>
    {
        public static ReferenceComparer Instance { get; } = new();


        bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);
        int IEqualityComparer<object>.GetHashCode(object target) => RuntimeHelpers.GetHashCode(target);
    }
}
