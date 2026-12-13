using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public partial class CollisionSpace<P>
    {
        public SpatialBounds<P>? Bounds { get; private set; }
        public bool HasBounds => Bounds.HasValue;
        public SpatialBoundsMode BoundsMode => _walls != null ? SpatialBoundsMode.Physical
            : HasBounds ? SpatialBoundsMode.Logical : SpatialBoundsMode.None;

        private List<ColliderHandle<P>> _walls;


        public void SetBounds(SpatialBounds<P> bounds, SpatialBoundsMode mode = SpatialBoundsMode.Logical)
        {
            ThrowIfInvalid();
            SpatialValidation.EnumValue(mode, nameof(mode));
            if (mode == SpatialBoundsMode.None)
            {
                ReplaceBounds(null, null);
                return;
            }

            if (mode == BoundsMode && Bounds is SpatialBounds<P> current
                && current.Minimum == bounds.Minimum && current.Maximum == bounds.Maximum)
                return;

            var walls = mode == SpatialBoundsMode.Physical ? CreateWalls(bounds) : null;
            ReplaceBounds(bounds, walls);
        }

        public void ClearBounds()
        {
            ThrowIfInvalid();
            ReplaceBounds(null, null);
        }

        private void ReplaceBounds(SpatialBounds<P>? bounds, List<ColliderHandle<P>> walls)
        {
            var previous = _walls;
            Bounds = bounds;
            _walls = walls;
            if (previous != null) ReleaseWalls(previous);
        }

        private List<ColliderHandle<P>> CreateWalls(SpatialBounds<P> bounds)
        {
            var min = bounds.Minimum;
            var max = bounds.Maximum;
            var size = max - min;
            var center = min + size * 0.5f;
            var threeD = typeof(P) == typeof(Vector3);
            if (size.X <= 0f || size.Y <= 0f || (threeD && size.Z <= 0f))
                throw new ArgumentOutOfRangeException(nameof(bounds), "Physical bounds require positive lengths.");

            // Keep the current enclosure intact until every new face has been created.
            var walls = new List<ColliderHandle<P>>(threeD ? 6 : 4);
            try
            {
                AddFaces(Vector3.UnitX, min.X, max.X);
                AddFaces(Vector3.UnitY, min.Y, max.Y);
                if (threeD) AddFaces(Vector3.UnitZ, min.Z, max.Z);
                return walls;
            }
            catch
            {
                ReleaseWalls(walls);
                throw;
            }

            void AddFaces(Vector3 axis, float lower, float upper)
            {
                // At large coordinates the offset must still move the wall outside the bounds.
                var half = 0.5f;
                while (lower - half == lower || upper + half == upper) half *= 2f;
                var plane = Vector3.One - axis;
                var wallSize = size * plane + axis * (2f * half);
                AddWall(center * plane + axis * (lower - half), wallSize);
                AddWall(center * plane + axis * (upper + half), wallSize);
            }

            void AddWall(Vector3 position, Vector3 dimensions)
            {
                SpatialValidation.Vector(position, nameof(bounds));
                var box = _bindings.CreateBoundaryBox(SpatialVector<P>.FromVector3(position),
                    SpatialVector<P>.FromVector3(dimensions));
                var wall = BindCreated<ColliderHandle<P>>(box, this, null, uint.MaxValue, uint.MaxValue);
                wall.IsBoundary = true;
                walls.Add(wall);
            }
        }

        private static void ReleaseWalls(List<ColliderHandle<P>> walls)
        {
            using var scope = SpatialDispatch.Enter();
            var errors = new List<Exception>();
            var callbacks = new List<Action>();
            foreach (var wall in walls) wall.Detach(errors, callbacks);
            SpatialDispatch.Complete(errors);
            SpatialDispatch.Notify(callbacks);
        }
    }
}
