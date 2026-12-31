using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Measures shapes against the cells of a terrain. A convex shape is its core of corners with a radius around it,
    // and everything is worked out in the local space of the terrain, where the cells are upright.
    internal static class RapierTiles2D
    {
        public readonly struct Hit
        {
            public float Distance { get; }
            public Vector2 Point { get; }
            public Vector2 Normal { get; }


            public Hit(float distance, Vector2 point, Vector2 normal)
            {
                Distance = distance;
                Point = point;
                Normal = normal;
            }

            public void Deconstruct(out float distance, out Vector2 point, out Vector2 normal) =>
                (distance, point, normal) = (Distance, Point, Normal);
        }

        // Internal
        private const int Iterations = 32;
        private const float Touching = 1e-5f;
        private const float GrazingSpeed = 1e-3f;
        private const float Facing = 0.05f;


        // Content
        // Finds the first cell the shape shrunk by the margin meets on its way. As in the engine, a cell it already
        // touches or overlaps only counts if the way leads into it.
        public static Hit? Cast(RapierCollider2D tile, RapierCollider2D collider, Vector2 direction, float distance,
            float margin)
        {
            var first = default(Hit?);
            foreach (var shape in LocalShapes(tile, collider, 0f, margin))
                first = Cast(tile, shape, tile.DirectionToLocal(direction), first?.Distance ?? distance) ?? first;
            return first;
        }

        private static Hit? Cast(RapierCollider2D tile, in RapierConvex2D shape, Vector2 velocity, float distance)
        {
            var (core, radius) = (shape.Corners, shape.Radius);
            var (minimum, maximum) = (shape.Minimum - new Vector2(Touching), shape.Maximum + new Vector2(Touching));
            var way = velocity * distance;
            var first = default(Hit?);
            var moved = new Vector2[core.Length];

            foreach (var cell in tile.CellsWithin(Vector2.Min(minimum, minimum + way),
                Vector2.Max(maximum, maximum + way)))
            {
                var low = new Vector2(cell.X, cell.Y) * tile.CellSize;
                var travelled = 0f;
                for (var iteration = 0; iteration < Iterations; iteration++)
                {
                    for (var index = 0; index < core.Length; index++) moved[index] = core[index] + velocity * travelled;
                    var (gap, point, normal) = Separation(moved, low, low + tile.CellSize);
                    gap -= radius;

                    // The gap along this direction never closes, so the cell is passed.
                    var speed = -Vector2.Dot(normal, velocity);
                    if (speed < GrazingSpeed) break;
                    if (gap <= Touching)
                    {
                        first = new Hit(travelled, tile.ToWorld(point), tile.DirectionToWorld(normal));
                        distance = travelled;
                        break;
                    }

                    travelled += gap / speed;
                    if (travelled > distance) break;
                }
            }

            return first;
        }

        // Finds the point of the terrain nearest to the turned shape and the direction from it that stops the turn.
        public static (Vector2 Point, Vector2 Normal) Nearest(RapierCollider2D tile, RapierCollider2D collider,
            float angle, float sign, float margin)
        {
            var (nearest, point, normal) = (float.MaxValue, Vector2.Zero, Vector2.UnitY);
            var (core, corner) = (Array.Empty<Vector2>(), Vector2.Zero);
            var around = new Vector2(collider.Reach);

            foreach (var shape in LocalShapes(tile, collider, angle, margin))
            {
                foreach (var cell in tile.CellsWithin(shape.Minimum - around, shape.Maximum + around))
                {
                    var low = new Vector2(cell.X, cell.Y) * tile.CellSize;
                    var found = Separation(shape.Corners, low, low + tile.CellSize);
                    if (found.Gap - shape.Radius >= nearest) continue;
                    (nearest, point, normal) = (found.Gap - shape.Radius, found.Point, found.Normal);
                    (core, corner) = (shape.Corners, low);
                }
            }

            // A corner that arrives beside another corner is nearest to it across the motion, not against it.
            var arm = point - tile.ToLocal(collider.Pose.Position);
            var motion = new Vector2(-arm.Y, arm.X) * sign;
            if (Vector2.Dot(normal, motion) > -Facing * motion.Length())
                normal = Separate(core, corner, corner + tile.CellSize, motion).Normal;

            return (tile.ToWorld(point), tile.DirectionToWorld(normal));
        }

        private static RapierConvex2D[] LocalShapes(RapierCollider2D tile, RapierCollider2D collider, float angle,
            float margin) =>
            Array.ConvertAll(collider.Shapes(angle, margin), shape => shape.Moved(tile.ToLocal));

        // The gap between the core and a cell, negative if they overlap, with the direction from the cell to the core.
        private static (float Gap, Vector2 Point, Vector2 Normal) Separation(Vector2[] core, Vector2 low, Vector2 high)
        {
            var (gap, normal) = Separate(core, low, high, Vector2.Zero);

            // Between two corners the shortest way is not along any of the sides.
            var (nearest, onCell, onCore) = (float.MaxValue, Support(low, high, normal), Vector2.Zero);
            if (gap <= Touching) return (gap, PointAt(core, low, high, normal), normal);

            for (var index = 0; index < core.Length; index++)
            {
                var from = core[index];
                Consider(Vector2.Clamp(from, low, high), from);
                if (core.Length == 1) break;

                var edge = core[(index + 1) % core.Length] - from;
                var squared = edge.LengthSquared();
                if (squared == 0f) continue;

                ConsiderCorner(low);
                ConsiderCorner(high);
                ConsiderCorner(new Vector2(low.X, high.Y));
                ConsiderCorner(new Vector2(high.X, low.Y));

                void ConsiderCorner(Vector2 corner) =>
                    Consider(corner, from + edge * Math.Clamp(Vector2.Dot(corner - from, edge) / squared, 0f, 1f));
            }

            var distance = MathF.Sqrt(nearest);
            return distance <= Touching ? (gap, onCell, normal) : (distance, onCell, (onCore - onCell) / distance);

            void Consider(Vector2 cellPoint, Vector2 corePoint)
            {
                var squared = (corePoint - cellPoint).LengthSquared();
                if (squared < nearest) (nearest, onCell, onCore) = (squared, cellPoint, corePoint);
            }
        }

        // The side of the core or the cell that separates them best, of those that face the motion if there is one.
        private static (float Gap, Vector2 Normal) Separate(Vector2[] core, Vector2 low, Vector2 high, Vector2 motion)
        {
            var (gap, normal) = (float.MinValue, motion == Vector2.Zero ? Vector2.UnitY : -Vector2.Normalize(motion));
            ConsiderAxis(Vector2.UnitX);
            ConsiderAxis(Vector2.UnitY);
            for (var index = 0; index < core.Length; index++)
            {
                var edge = core[(index + 1) % core.Length] - core[index];
                var length = edge.Length();
                if (length > 0f) ConsiderAxis(new Vector2(-edge.Y, edge.X) / length);
            }

            return (gap, normal);

            void ConsiderAxis(Vector2 axis)
            {
                var (least, most) = (float.MaxValue, float.MinValue);
                foreach (var point in core)
                {
                    var along = Vector2.Dot(point, axis);
                    least = MathF.Min(least, along);
                    most = MathF.Max(most, along);
                }

                var above = least - Vector2.Dot(Support(low, high, axis), axis);
                var below = Vector2.Dot(Support(low, high, -axis), axis) - most;
                if (above > gap && Faces(axis)) (gap, normal) = (above, axis);
                if (below > gap && Faces(-axis)) (gap, normal) = (below, -axis);
            }

            bool Faces(Vector2 axis) =>
                motion == Vector2.Zero || Vector2.Dot(axis, motion) < -Facing * motion.Length();
        }

        // The point of the cell where the core touches it along the normal.
        private static Vector2 PointAt(Vector2[] core, Vector2 low, Vector2 high, Vector2 normal)
        {
            var deepest = core[0];
            foreach (var point in core)
            {
                if (Vector2.Dot(point - deepest, normal) < -Touching) deepest = point;
            }

            var middle = Vector2.Clamp(deepest, low, high);
            var surface = Support(low, high, normal);
            if (MathF.Abs(normal.X) > 1f - Touching) return new Vector2(surface.X, middle.Y);
            if (MathF.Abs(normal.Y) > 1f - Touching) return new Vector2(middle.X, surface.Y);
            return surface;
        }

        private static Vector2 Support(Vector2 low, Vector2 high, Vector2 direction) =>
            new(direction.X >= 0f ? high.X : low.X, direction.Y >= 0f ? high.Y : low.Y);
    }
}
