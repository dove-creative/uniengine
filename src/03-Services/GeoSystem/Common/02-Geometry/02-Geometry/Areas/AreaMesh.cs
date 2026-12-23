using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    /// <summary>
    /// The ground that several areas cover together, in triangles that do not lie on each other. The positions are
    /// rounded to 1/4096 of a unit of length.
    /// </summary>
    public class AreaMesh
    {
        // Front
        public IReadOnlyList<Vector2> Positions { get; }
        /// <summary>
        /// The corners of each triangle as numbers of the Positions, counterclockwise.
        /// </summary>
        public IReadOnlyList<(int A, int B, int C)> Triangles { get; }


        // Content
        internal AreaMesh(IEnumerable<Area> areas, Vector2 min, Vector2 max)
        {
            var (low, high) = (new GridPoint(min), new GridPoint(max));
            var box = new GridBox(low, high);
            var ways = box.Cut(areas
                .Where(area => area.Min.X < max.X && area.Min.Y < max.Y && area.Max.X > min.X && area.Max.Y > min.Y)
                .Select(area => area.Edges.Select(edge => new GridPoint(edge.From)).ToArray()));
            var triangulator = new AreaTriangulator(new AreaArrangement(ways, box).FindBorder());

            // Far away from 0 several points of the grid have the same position.
            var positions = new Dictionary<Vector2, int>();
            var numbers = triangulator.Points.Select(point =>
            {
                var position = point.ToPosition();
                // The border itself is not rounded.
                position = new Vector2(
                    point.X == low.X ? min.X : point.X == high.X ? max.X : position.X,
                    point.Y == low.Y ? min.Y : point.Y == high.Y ? max.Y : position.Y);
                if (!positions.TryGetValue(position, out var number))
                    positions.Add(position, number = positions.Count);
                return number;
            }).ToArray();
            Positions = positions.Keys.ToArray();
            // A triangle can be so thin that it lies on its back when it is not rounded.
            Triangles = triangulator.Triangles.Select(each => (numbers[each.A], numbers[each.B], numbers[each.C]))
                .Where(each => HasRoom(each.Item1, each.Item2, each.Item3)).ToArray();
        }

        private bool HasRoom(int a, int b, int c)
        {
            var (from, one, other) = (Positions[a], Positions[b], Positions[c]);
            return ((double)one.X - from.X) * ((double)other.Y - from.Y)
                > ((double)one.Y - from.Y) * ((double)other.X - from.X);
        }
    }
}
