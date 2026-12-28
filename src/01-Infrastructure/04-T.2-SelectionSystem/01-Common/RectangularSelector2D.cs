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
        // Front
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
        // How far the sides are turned from the axes, in degrees, such as by a view that is turned. The corners stay.
        public float Rotation
        {
            get => _rotation;
            set => _rotation = float.IsNaN(value) || float.IsInfinity(value)
                ? throw new ArgumentOutOfRangeException(nameof(Rotation)) : value;
        }
        // Whether only shapes that lie inside as a whole are found, and none that the border cuts.
        public bool IsEnclosing { get; set; }
        // Around the rectangle, from Start on.
        public IReadOnlyList<Vector2> Corners
        {
            get
            {
                var (along, across) = GetSides();
                return new[] { Start, Start + along, End, Start + across };
            }
        }

        // Internal
        // Engines may reject a shape without an area, which a drag along one axis would be.
        private const float MinSize = 0.001f;
        private Vector2 _start;
        private Vector2 _end;
        private float _rotation;


        // Content
        public RectangularSelector2D(CollisionSpace2D space) =>
            Space = space ?? throw new ArgumentNullException(nameof(space));

        public override IReadOnlyList<ColliderHandle> Select()
        {
            var (along, across) = GetSides();
            var found = new List<ColliderHandle>();
            foreach (var handle in FindTouched(Start, End, new Vector2(along.Length(), across.Length())))
                if (Allows(handle)) found.Add(handle);
            if (!IsEnclosing || found.Count == 0) return Distinct(found);

            // A shape is of one piece, so it lies inside when it touches the rectangle but none of its sides.
            var corners = Corners;
            var cut = new HashSet<ColliderHandle>(ColliderHandleComparer.Instance);
            for (int i = 0; i < corners.Count; i++)
            {
                var length = (i % 2 == 0 ? along : across).Length();
                cut.UnionWith(FindTouched(corners[i], corners[(i + 1) % corners.Count],
                    i % 2 == 0 ? new Vector2(length, 0f) : new Vector2(0f, length)));
            }
            found.RemoveAll(cut.Contains);

            return Distinct(found);
        }

        // The box has the same rotation as the rectangle, and its middle lies between two places.
        private IReadOnlyList<ColliderHandle<Vector2>> FindTouched(Vector2 from, Vector2 to, Vector2 size) =>
            Space.OverlapBox(
                new Transform2D((from + to) / 2f, Rotation), Vector2.Max(size, new Vector2(MinSize)));

        // From Start to the two corners beside it.
        private (Vector2 Along, Vector2 Across) GetSides()
        {
            var way = End - Start;
            // Exact without a rotation.
            if (Rotation == 0f) return (new Vector2(way.X, 0f), new Vector2(0f, way.Y));

            var angle = Rotation * MathF.PI / 180f;
            var axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var along = axis * Vector2.Dot(way, axis);
            return (along, way - along);
        }
    }
}
