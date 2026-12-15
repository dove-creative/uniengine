namespace BlackThunder.UniEngine.SpatialSystem
{
    // What an agency can read from the space it is connected to; the bounds are changed through the space itself.
    public interface ICollisionSpace<TPosition>
    {
        bool IsValid { get; }
        bool IsDisposed { get; }
        SpatialBounds<TPosition>? Bounds { get; }
        SpatialBoundsMode BoundsMode { get; }
    }
}
