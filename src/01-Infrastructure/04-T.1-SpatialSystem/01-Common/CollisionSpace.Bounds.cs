using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public partial class CollisionSpace<TPosition>
    {
        public SpatialBounds<TPosition>? Bounds { get; private set; }
        public bool HasBounds => Bounds.HasValue;
        public SpatialBoundsMode BoundsMode => _walls != null ? SpatialBoundsMode.Physical
            : HasBounds ? SpatialBoundsMode.Logical : SpatialBoundsMode.None;

        private List<ColliderHandle<TPosition>> _walls;


        public void SetBounds(SpatialBounds<TPosition> bounds, SpatialBoundsMode mode = SpatialBoundsMode.Logical)
        {
            ThrowIfInvalid();
            SpatialValidation.EnumValue(mode, nameof(mode));
            ApplyBounds(bounds, mode, Agency != null);
        }

        public void ClearBounds()
        {
            ThrowIfInvalid();
            ReplaceBounds(null, null);
        }

        // Reads the agency's request again when it reports a change.
        private void ApplyRequestedBounds()
        {
            ThrowIfInvalid();
            var request = Agency?.RequestedBounds;
            if (request.HasValue) ApplyBounds(request.Value.Bounds, request.Value.Mode, true);
        }

        private void ApplyBounds(SpatialBounds<TPosition>? bounds, SpatialBoundsMode mode, bool createWalls)
        {
            if (mode == SpatialBoundsMode.None)
            {
                ReplaceBounds(null, null);
                return;
            }

            var value = bounds ?? throw new ArgumentNullException(nameof(bounds));
            if (mode == BoundsMode && Bounds is SpatialBounds<TPosition> current
                && current.Minimum == value.Minimum && current.Maximum == value.Maximum)
                return;

            var walls = mode == SpatialBoundsMode.Physical ? CreateWalls(value, createWalls) : null;
            ReplaceBounds(value, walls);
        }

        private void ReplaceBounds(SpatialBounds<TPosition>? bounds, List<ColliderHandle<TPosition>> walls)
        {
            var previous = _walls;
            Bounds = bounds;
            _walls = walls;
            if (previous != null) ReleaseWalls(previous);
        }

        private static void RequirePhysicalBounds(SpatialBounds<TPosition> bounds)
        {
            var size = bounds.Maximum - bounds.Minimum;
            if (size.X <= 0f || size.Y <= 0f || (typeof(TPosition) == typeof(Vector3) && size.Z <= 0f))
                throw new ArgumentOutOfRangeException(nameof(bounds), "Physical bounds require positive lengths.");
        }

        // Unconnected walls stay reserved until the space connects to an agency.
        private List<ColliderHandle<TPosition>> CreateWalls(SpatialBounds<TPosition> bounds, bool createObjects)
        {
            RequirePhysicalBounds(bounds);
            var min = bounds.Minimum;
            var max = bounds.Maximum;
            var size = max - min;
            var center = min + size * 0.5f;
            var threeD = typeof(TPosition) == typeof(Vector3);

            // Keep the current enclosure intact until every new face has been created.
            var walls = new List<ColliderHandle<TPosition>>(threeD ? 6 : 4);
            try
            {
                AddFaces(Vector3.UnitX, min.X, max.X);
                AddFaces(Vector3.UnitY, min.Y, max.Y);
                if (threeD) AddFaces(Vector3.UnitZ, min.Z, max.Z);
                if (createObjects) foreach (var wall in walls) CreateObject(wall);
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
                var wallCenter = SpatialVector<TPosition>.FromVector3(position);
                var wallSize = SpatialVector<TPosition>.FromVector3(dimensions);
                var wall = CreateWall();
                wall.IsBoundary = true;

                walls.Add(wall);
                wall.CreateObject = () => _bindings.CreateBoundaryBox(wallCenter, wallSize);
                _reservedObjects.Add(wall);
            }
        }

        // Creates the handle of one wall; the space is its subject and every layer meets it.
        protected virtual ColliderHandle<TPosition> CreateWall() =>
            new(this, this, null, uint.MaxValue, uint.MaxValue);

        private static void ReleaseWalls(List<ColliderHandle<TPosition>> walls)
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
