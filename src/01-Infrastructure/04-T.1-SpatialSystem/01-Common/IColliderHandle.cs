using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderHandle
    {
        object Subject { get; }
        IReadOnlyList<string> Tags { get; }
        uint Layers { get; }
        uint Masks { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
    }

    public interface IColliderHandle<TPosition> : IColliderHandle
    {
        IReadOnlyList<CollisionInfo<TPosition>> Collisions { get; }
    }
}
