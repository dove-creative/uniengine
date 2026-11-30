using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    internal sealed class ColliderHandleComparer : IEqualityComparer<ColliderHandle>
    {
        public static ColliderHandleComparer Instance { get; } = new();
        public bool Equals(ColliderHandle first, ColliderHandle second) => ReferenceEquals(first, second);
        public int GetHashCode(ColliderHandle handle) => RuntimeHelpers.GetHashCode(handle);
    }
}
