using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    public static class UnityPointerExtensions
    {
        public static IPointer<TPosition> CreatePointer<TPosition>(this SelectionSystem selection,
            CollisionSpace<TPosition> space, U.Camera camera, SpatialQueryFilter? filter = null)
        {
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            if (space == null) throw new ArgumentNullException(nameof(space));
            if (typeof(TPosition) == typeof(Vector2) && !(space.Agency is CollisionAgency2DUnity))
                throw new ArgumentException("A Unity 2D collision agency is required.", nameof(space));
            var pointer = new PointerUnity<TPosition>(camera, filter);
            selection.RegisterQuery(space, pointer);
            return pointer;
        }
    }
}
