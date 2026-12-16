using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    // Finds every collider whose shape overlaps the world rectangle between two opposite corners.
    public class RectangularSelector2D : Selector
    {
        public CollisionSpace2D Space { get; }
        public Vector2 Start
        {
            get => _start;
            set => _start = ValidatePoint(value, nameof(Start));
        }
        public Vector2 End
        {
            get => _end;
            set => _end = ValidatePoint(value, nameof(End));
        }

        // Engines may reject a shape without an area, which a drag along one axis would be.
        private const float MinSize = 0.001f;
        private Vector2 _start;
        private Vector2 _end;


        public RectangularSelector2D(CollisionSpace2D space) =>
            Space = space ?? throw new ArgumentNullException(nameof(space));

        public override IReadOnlyList<ColliderHandle> Select()
        {
            var size = Vector2.Max(Vector2.Abs(End - Start), new Vector2(MinSize));
            var found = new List<ColliderHandle>();
            foreach (var handle in Space.OverlapBox(new Transform2D((Start + End) / 2f, 0f), size))
                if (Allows(handle)) found.Add(handle);

            return Distinct(found);
        }
    }
}
