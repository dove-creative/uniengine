using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // Terrain made of equal cells of a grid that acts as one collider, so nothing catches on the seams between them.
    // The cell (x, y) reaches from x to x + 1 cell sizes along the local axes. It only blocks others: it is never
    // attached to a body, and moves cannot be checked for the terrain itself.
    public class TileCollider2D : ColliderHandle2D
    {
        // Front
        public Vector2 CellSize { get; private set; }

        // Each cell once, in the order they were first given. Setting them replaces the whole terrain at once.
        public IReadOnlyList<Vector2Int> Cells
        {
            get => ReadValue(_cells);
            set
            {
                RequireMutable();
                WriteValue(_cells, Distinct(value, nameof(value)));
            }
        }

        // Internal
        // Farther cells could no longer be told apart by the single-precision positions of an engine.
        internal const int FarthestCell = 1000000;
        private readonly ColliderValue<IReadOnlyList<Vector2Int>> _cells;


        // Content
        public TileCollider2D(
            CollisionSpace<Vector2> space,
            object subject,
            ColliderCallbacks<Vector2> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks) => _cells = AddValue<IReadOnlyList<Vector2Int>>();

        internal override bool Accepts(ColliderBindings bindings) => bindings is TileColliderBindings2D;
        internal override void Bind(ColliderBindings bindings)
        {
            base.Bind(bindings);
            var shape = (TileColliderBindings2D)bindings;
            CellSize = shape.CellSize;
            _cells.Binding = shape.Cells;
        }

        // Reserves the values the space creates the object from.
        internal void Reserve(Transform2D pose, Vector2 cellSize, IReadOnlyList<Vector2Int> cells)
        {
            ReservePose(pose);
            CellSize = cellSize;
            _cells.Reserve(cells);
        }

        internal IColliderObject2D Create(CollisionAgencyWorldBindings2D world)
        {
            RequireSupport(world);
            return world.CreateTiles(TakePose(), CellSize, _cells.Take());
        }

        internal static void RequireSupport(CollisionAgencyWorldBindings2D world)
        {
            if (world.CreateTiles == null)
                throw new NotSupportedException("The connected engine does not support tile colliders.");
        }

        internal static IReadOnlyList<Vector2Int> Distinct(IEnumerable<Vector2Int> cells, string name)
        {
            if (cells == null) throw new ArgumentNullException(name);
            var seen = new HashSet<Vector2Int>();
            var distinct = new List<Vector2Int>();

            foreach (var cell in cells)
            {
                if (cell.X < -FarthestCell || cell.X > FarthestCell || cell.Y < -FarthestCell || cell.Y > FarthestCell)
                    throw new ArgumentOutOfRangeException(name, "A cell is too far from the origin of its terrain.");
                if (seen.Add(cell)) distinct.Add(cell);
            }

            return distinct.AsReadOnly();
        }
    }
}
