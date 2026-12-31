using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using R2 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier2DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Moves and turns against tile terrains. The engine's own check of a turn passes through them silently, and its
    // check of a slanted move leaves out cells beside the way.
    internal sealed partial class RapierSpaceContext2D
    {
        // Internal
        private const float TileTurnStep = 0.5f;
        private readonly HashSet<RapierCollider2D> _tiles = new();


        // Content
        // Finds the first terrain the shrunk shape meets within the distance, and brings it back to the real surface.
        private AgencyMoveHit2D? CastMoveIntoTiles(RapierCollider2D collider, Vector2 direction, float distance,
            float length, float margin)
        {
            var first = default(RapierTiles2D.Hit?);
            var blocker = default(RapierCollider2D);
            foreach (var tile in _tiles)
            {
                if (!Blocks(tile, collider)) continue;

                var hit = RapierTiles2D.Cast(tile, collider, direction, first?.Distance ?? distance, margin);
                if (hit.HasValue) (first, blocker) = (hit, tile);
            }

            if (!first.HasValue) return null;

            var (reached, point, normal) = first.Value;
            var speed = -Vector2.Dot(normal, direction);
            var fraction = (reached - margin / MathF.Max(speed, GrazingSpeed)) / length;
            if (fraction >= 1f) return null;
            return new AgencyMoveHit2D(blocker.ColliderObject, MathF.Max(fraction, 0f), point, normal);
        }

        private static bool Blocks(RapierCollider2D tile, RapierCollider2D collider) => tile.Active && !tile.IsTrigger
            && (tile.Groups.Memberships & collider.Groups.Filter) != 0
            && (collider.Groups.Memberships & tile.Groups.Filter) != 0;

        // Finds where the shrunk shape first meets a terrain, up to the end in radians.
        private AgencyMoveHit2D? CastRotateIntoTiles(RapierCollider2D collider, in R2.QueryOptions query, float sign,
            float end, float total, float margin)
        {
            var radius = collider.TurnRadius;
            if (_tiles.Count == 0 || radius == 0f || !NearTiles(collider, query)) return null;

            var filter = query;
            var tolerance = MathF.Max(margin * 0.25f, radius * 1e-4f);
            // The end may be an angle at which the terrain is only just reached.
            end += tolerance / radius;
            var hit = default((float Angle, RapierCollider2D Tile)?);
            for (var start = 0f; start < end && !hit.HasValue; start += TileTurnStep)
                hit = Search(start, MathF.Min(start + TileTurnStep, end));
            if (!hit.HasValue) return null;

            var (angle, tile) = hit.Value;
            var fraction = TurnBack(collider, query, tile.Native, angle, sign) / total;
            if (fraction >= 1f) return null;

            var (point, normal) = RapierTiles2D.Nearest(tile, collider, angle * sign, sign, margin);
            return new AgencyMoveHit2D(tile.ColliderObject, fraction, point, normal);

            // No point of the shape gets farther from the middle pose than it travels in half of the turn. If the shape
            // grown by that much is clear, so is the whole turn; otherwise its halves are searched in order.
            (float, RapierCollider2D)? Search(float from, float to)
            {
                var half = (to - from) * 0.5f;
                var middle = from + half;
                var found = TileAt(collider, middle * sign, radius * half - margin, filter);
                if (found == null) return null;
                if (radius * half <= tolerance) return (middle, found);
                return Search(from, middle) ?? Search(middle, to);
            }
        }

        private bool NearTiles(RapierCollider2D collider, in R2.QueryOptions query)
        {
            var circle = R2.Ball(collider.Reach);
            try { return FirstTile(new R2.Pose(collider.Pose.Position, 0f), circle, query) != null; }
            finally { R2.r2FreeSharedShape(circle); }
        }

        private RapierCollider2D TileAt(RapierCollider2D collider, float angle, float growth, in R2.QueryOptions query)
        {
            var shape = collider.CreateShape(growth);
            try { return FirstTile(collider.Turned(angle), shape, query); }
            finally { R2.r2FreeSharedShape(shape); }
        }

        private RapierCollider2D FirstTile(R2.Pose pose, IntPtr shape, in R2.QueryOptions query)
        {
            foreach (var native in Intersect(pose, shape, query))
            {
                if (_colliders.TryGetValue(native.Key, out var found) && found.IsTiles) return found;
            }

            return null;
        }
    }
}
