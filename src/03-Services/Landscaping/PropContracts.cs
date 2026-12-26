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

    // How a prop lies. The app turns and flips it, because only the app knows its axes.
    public readonly struct PropPlacement<P>
    {
        public P Point { get; }

        // The unit direction of the line. Props without a line keep their own direction.
        public bool HasDirection { get; }
        public P Direction { get; }

        // Degrees from the direction, or from the prop's own direction when there is no line.
        public float Angle { get; }
        public bool IsFlipped { get; }

        public PropPlacement(P point, bool hasDirection, P direction, float angle, bool isFlipped)
        {
            Point = point;
            HasDirection = hasDirection;
            Direction = direction;
            Angle = angle;
            IsFlipped = isFlipped;
        }
    }

    public interface IPropPlacer<P>
    {
        void Move(IProp prop, PropPlacement<P> placement);

        // Ownership transfers only after the entire call succeeds.
        void Place(IReadOnlyList<IProp> props);
    }
}
