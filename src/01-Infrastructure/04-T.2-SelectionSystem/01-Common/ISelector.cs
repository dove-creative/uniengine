using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    public interface ISelector
    {
        uint Layers { get; set; }
        uint Masks { get; set; }
        IReadOnlyList<ColliderHandle> Select();
    }

    public interface IRaySelector : ISelector
    {
        IReadOnlyList<ColliderHandle> SelectNext();
    }

    public interface IRaySelector<TPosition> : IRaySelector
    {
        SpatialRaycastHit<TPosition>? Hit { get; }
    }

    public interface IRaySelector2D : IRaySelector<Vector2>
    {
        CollisionSpace<Vector2> Space { get; }
    }

    public interface IRaySelector3D : IRaySelector<Vector3>
    {
        CollisionSpace<Vector3> Space { get; }
    }

    public interface IRectangularSelector : ISelector
    {
        Vector2 Start { get; set; }
        Vector2 End { get; set; }
    }

    public interface IRectangularSelector2D : IRectangularSelector
    {
        CollisionSpace<Vector2> Space { get; }
    }

    public interface IRectangularSelector3D : IRectangularSelector
    {
        CollisionSpace<Vector3> Space { get; }
    }
}
