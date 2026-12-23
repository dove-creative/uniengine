using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    internal static class AreaFixture
    {
        // Areas --------------------
        // Through some corners and back to the first one, with a segment for each side.
        public static Area CreateArea(params Vector2[] corners) => new(corners.Select((corner, i) =>
            new Planar.Segment(new Planar.Node(corner), new Planar.Node(corners[(i + 1) % corners.Length]))).ToArray());

        public static Area CreateBox(float left, float bottom, float right, float top) => CreateArea(
            new Vector2(left, bottom), new Vector2(right, bottom), new Vector2(right, top), new Vector2(left, top));

        // Answers --------------------
        // How often the corners go around a position, counted by the angles.
        public static int CountTurns(IReadOnlyList<Vector2> corners, Vector2 position)
        {
            var turn = 0d;
            for (int i = 0; i < corners.Count; i++)
            {
                var (one, other) = (corners[i] - position, corners[(i + 1) % corners.Count] - position);
                turn += Math.Atan2((double)one.X * other.Y - (double)one.Y * other.X, Vector2.Dot(one, other));
            }

            return (int)Math.Round(turn / (2d * Math.PI));
        }

        public static float GetDistance(IReadOnlyList<Vector2> corners, Vector2 position) =>
            corners.Select((from, i) =>
            {
                var way = corners[(i + 1) % corners.Count] - from;
                var rate = way == Vector2.Zero ? 0f : Vector2.Dot(position - from, way) / way.LengthSquared();
                return Vector2.Distance(position, from + way * Math.Clamp(rate, 0f, 1f));
            }).Min();

        // Meshes --------------------
        public static float GetArea(this AreaMesh mesh) => mesh.Triangles.Sum(each =>
        {
            var (from, one, other) = (
                mesh.Positions[each.A], mesh.Positions[each.B] - mesh.Positions[each.A],
                mesh.Positions[each.C] - mesh.Positions[each.A]);
            return (one.X * other.Y - one.Y * other.X) / 2f;
        });

        public static Vector2[] GetCorners(this AreaMesh mesh, (int A, int B, int C) triangle) =>
            new[] { mesh.Positions[triangle.A], mesh.Positions[triangle.B], mesh.Positions[triangle.C] };

        public static int CountTriangles(this AreaMesh mesh, Vector2 position) =>
            mesh.Triangles.Count(each => CountTurns(mesh.GetCorners(each), position) == 1);

        // What the mesh covers along a line that it does not go over, from the smallest coordinates to the largest.
        public static (Vector2 From, Vector2 To)[] FindCovered(this AreaMesh mesh, Func<Vector2, bool> isOnLine)
        {
            var covered = new List<(Vector2 From, Vector2 To)>();
            var sides = mesh.Triangles.Select(mesh.GetCorners).SelectMany(corners =>
                    corners.Select((corner, i) => (From: corner, To: corners[(i + 1) % 3])))
                .Where(side => isOnLine(side.From) && isOnLine(side.To)).Select(side =>
                    side.From.X + side.From.Y < side.To.X + side.To.Y ? side : (From: side.To, To: side.From));

            foreach (var side in sides.OrderBy(side => side.From.X + side.From.Y))
                if (covered.Count > 0 && covered[^1].To == side.From) covered[^1] = (covered[^1].From, side.To);
                else covered.Add(side);

            return covered.ToArray();
        }

        // Every triangle lies counterclockwise, and two of them only have a side or a corner in common.
        public static void CheckMesh(AreaMesh mesh)
        {
            var sides = new HashSet<(int, int)>();
            foreach (var (a, b, c) in mesh.Triangles)
                foreach (var side in new[] { (a, b), (b, c), (c, a) })
                    Assert.That(sides.Add(side), $"{mesh.Positions[side.Item1]} to {mesh.Positions[side.Item2]}");
            Assert.That(mesh.Positions, Is.Unique);

            foreach (var (a, b, c) in mesh.Triangles)
            {
                var (from, one, other) = (mesh.Positions[a], mesh.Positions[b], mesh.Positions[c]);
                Assert.That(((double)one.X - from.X) * ((double)other.Y - from.Y),
                    Is.GreaterThan(((double)one.Y - from.Y) * ((double)other.X - from.X)), $"{from} {one} {other}");
            }
        }
    }
}
