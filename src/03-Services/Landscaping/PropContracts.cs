using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Landscaping
{
    public interface IProp : IDisposable { }

    // The prop owns its collider and releases it when disposed.
    public interface ISpatialProp<P> : IProp
    {
        ColliderHandle<P> Collider { get; }
    }

    public interface IPropFactory
    {
        // The same random values must give the same look and tags, because a prop can be released and made again.
        IProp Create(Random random);
    }

    public interface IPropPlacer<P>
    {
        void Move(IProp prop, P point);

        // Ownership transfers only after the entire call succeeds.
        void Place(IReadOnlyList<IProp> props);
    }
}
