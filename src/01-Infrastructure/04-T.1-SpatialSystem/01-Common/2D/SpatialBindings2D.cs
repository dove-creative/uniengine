using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderBindings2D : ColliderBindings
    {
        public SpatialProperty<Transform2D> Pose { get; }


        public ColliderBindings2D(
            SpatialProperty<Transform2D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(enabled, isTrigger, isValid, setFilter, release, isActive, prepare) =>
            Pose = SpatialValidation.Required(pose, nameof(pose));
    }

    public class BoxColliderBindings2D : ColliderBindings2D
    {
        public SpatialProperty<Vector2> Size { get; }
        public SpatialProperty<Vector2> Offset { get; }


        public BoxColliderBindings2D(
            SpatialProperty<Vector2> size,
            SpatialProperty<Vector2> offset,
            SpatialProperty<Transform2D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(pose, enabled, isTrigger, isValid, setFilter, release, isActive, prepare)
        {
            Size = SpatialValidation.Required(size, nameof(size));
            Offset = SpatialValidation.Required(offset, nameof(offset));
        }
    }

    public class CircleColliderBindings2D : ColliderBindings2D
    {
        public SpatialProperty<float> Radius { get; }
        public SpatialProperty<Vector2> Offset { get; }


        public CircleColliderBindings2D(
            SpatialProperty<float> radius,
            SpatialProperty<Vector2> offset,
            SpatialProperty<Transform2D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(pose, enabled, isTrigger, isValid, setFilter, release, isActive, prepare)
        {
            Radius = SpatialValidation.Required(radius, nameof(radius));
            Offset = SpatialValidation.Required(offset, nameof(offset));
        }
    }

    public class CapsuleColliderBindings2D : ColliderBindings2D
    {
        public SpatialProperty<Vector2> Size { get; }
        public SpatialProperty<Vector2> Offset { get; }
        public SpatialProperty<CapsuleDirection2D> Direction { get; }


        public CapsuleColliderBindings2D(
            SpatialProperty<Vector2> size,
            SpatialProperty<Vector2> offset,
            SpatialProperty<CapsuleDirection2D> direction,
            SpatialProperty<Transform2D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(pose, enabled, isTrigger, isValid, setFilter, release, isActive, prepare)
        {
            Size = SpatialValidation.Required(size, nameof(size));
            Offset = SpatialValidation.Required(offset, nameof(offset));
            Direction = SpatialValidation.Required(direction, nameof(direction));
        }
    }

    public class TileColliderBindings2D : ColliderBindings2D
    {
        public Vector2 CellSize { get; }
        public SpatialProperty<IReadOnlyList<Vector2Int>> Cells { get; }


        public TileColliderBindings2D(
            Vector2 cellSize,
            SpatialProperty<IReadOnlyList<Vector2Int>> cells,
            SpatialProperty<Transform2D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(pose, enabled, isTrigger, isValid, setFilter, release, isActive, prepare)
        {
            CellSize = cellSize;
            Cells = SpatialValidation.Required(cells, nameof(cells));
        }
    }

    public class CompositeColliderBindings2D : ColliderBindings2D
    {
        public SpatialProperty<IReadOnlyList<CompositePart2D>> Parts { get; }


        public CompositeColliderBindings2D(
            SpatialProperty<IReadOnlyList<CompositePart2D>> parts,
            SpatialProperty<Transform2D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
            : base(pose, enabled, isTrigger, isValid, setFilter, release, isActive, prepare) =>
            Parts = SpatialValidation.Required(parts, nameof(parts));
    }
}
