using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    // Compares the meshes of a road with its table, by asking at many places what lies there when it is seen from
    // above.
    internal static class RoadMeshFixture
    {
        private const float LineWidth = 0.15f;

        // A triangle on the ground.
        public readonly struct Tile
        {
            public RoadMaterial Material { get; }

            // Internal
            private readonly Vector2[] _corners;
            private readonly Vector2 _min;
            private readonly Vector2 _max;


            // Content
            public Tile(Face face)
            {
                Material = (RoadMaterial)face.Material;
                _corners = face.Vertices.Select(vertex => new Vector2(vertex.Position.X, vertex.Position.Z)).ToArray();
                (_min, _max) = (_corners.Aggregate(Vector2.Min), _corners.Aggregate(Vector2.Max));
            }

            // Only a triangle that is seen from above covers anything.
            public bool Covers(Vector2 point)
            {
                if (point != Vector2.Clamp(point, _min, _max)) return false;

                for (int i = 0; i < 3; i++)
                {
                    var (way, offset) = (_corners[(i + 1) % 3] - _corners[i], point - _corners[i]);
                    if (way.Y * offset.X - way.X * offset.Y < -1e-4f) return false;
                }

                return true;
            }
        }

        public static IEnumerable<Element> GetElements(Structure structure)
        {
            var blueprint = structure.Blueprint;
            return blueprint.Surfaces.Select(surface => surface.Element)
                .Concat(blueprint.Areas.Select(area => area.Element))
                .Concat(blueprint.Shapes.Select(shape => shape.Element));
        }

        public static IEnumerable<Element> GetElements(RoadMesh mesh) => GetElements(mesh.Structure);

        public static Element[] GetElements(Structure structure, RoadMaterial material) => GetElements(structure)
            .Where(element => GetFaces(element).Any(face => face.Material == (int)material)).ToArray();

        public static Element[] GetElements(RoadMesh mesh, RoadMaterial material) =>
            GetElements(mesh.Structure, material);

        public static Tile[] GetTiles(Structure structure) =>
            GetElements(structure).SelectMany(GetFaces).Select(face => new Tile(face)).ToArray();

        // As it is seen from above.
        private static float GetArea(Face face) => Vector3.Cross(
            face.Vertices[1].Position - face.Vertices[0].Position,
            face.Vertices[2].Position - face.Vertices[0].Position).Y / 2f;

        public static float GetArea(Structure structure, RoadMaterial material) =>
            GetElements(structure, material).SelectMany(GetFaces).Sum(GetArea);

        public static float GetArea(RoadMesh mesh, RoadMaterial material) => GetArea(mesh.Structure, material);

        public static void CheckSeenFromAbove(RoadMesh mesh) => CheckSeenFromAbove(mesh.Structure);

        // Triangles without a width may lie either way.
        public static void CheckSeenFromAbove(Structure structure)
        {
            foreach (var face in GetElements(structure).SelectMany(GetFaces))
                Assert.That(GetArea(face), Is.GreaterThan(-1e-3f), () =>
                    $"{(RoadMaterial)face.Material}: {string.Join(", ", face.Vertices.Select(each => each.Position))},"
                    + $" {string.Join(", ", face.UVs)}");
        }

        // Across the road lies what the table says. The function has the place on the ground for a distance along the
        // road and one to the right of its baseline. Near the edge of something nothing is asked about it.
        public static void CheckLikeTable(
            RoadMesh mesh, Func<float, float, Vector2> getPlace, IEnumerable<float> distances)
        {
            var borders = mesh.Road.Borders;
            var tiles = GetTiles(mesh.Structure);

            foreach (var distance in distances)
            {
                var beside = borders.Where(border => border.From <= distance && distance <= border.To).ToArray();
                var offsets = beside.Select(border => border.GetOffset(distance)).DefaultIfEmpty().ToArray();
                var zones = beside.SelectMany(border => new[] { border.Left, border.Right })
                    .Where(piece => piece?.Kind == PieceKind.Zone).Distinct()
                    .Select(piece => piece.GetSides(distance)).ToArray();

                // The middle and both outer lines at each border, and places over the whole width.
                var (first, last) = (offsets.Min() - 1f - mesh.Road.Shoulder, offsets.Max() + 1f + mesh.Road.Shoulder);
                var sides = offsets
                    .SelectMany(offset => new[] { offset - LineWidth / 2f, offset, offset + LineWidth / 2f })
                    .Concat(Enumerable.Range(0, 20).Select(i => first + (last - first) * i / 19f));

                foreach (var side in sides)
                {
                    var point = getPlace(distance, side);
                    var found = tiles.Where(tile => tile.Covers(point)).Select(tile => tile.Material).ToHashSet();

                    var shoulder = beside.Length > 0 ? mesh.Road.Shoulder : 0f;
                    Check(RoadMaterial.Pavement, IsIn((offsets.Min() - shoulder, offsets.Max() + shoulder)));
                    Check(RoadMaterial.Zone, zones.Length == 0 ? false : Combine(zones.Select(IsIn)));
                    Check(RoadMaterial.White, IsOn(border => border.Left == null || border.Right == null));
                    Check(RoadMaterial.WhiteDashed, IsOn(border => border.Kind == LineKind.Dashed));
                    Check(RoadMaterial.Yellow, IsOn(border =>
                        border.Kind != LineKind.Dashed && border.Left != null && border.Right != null));

                    void Check(RoadMaterial material, bool? isThere)
                    {
                        if (isThere == null) return;
                        Assert.That(found.Contains(material), Is.EqualTo(isThere),
                            $"{material} at {distance}, {side}, where there is {string.Join(", ", found)}");
                    }

                    bool? IsIn((float Left, float Right) area) =>
                        Math.Abs(side - area.Left) < 0.05f || Math.Abs(side - area.Right) < 0.05f
                            ? null
                            : area.Left < side && side < area.Right;

                    bool? IsOn(Func<Border, bool> isPart) => Combine(beside.Where(isPart).Select(border =>
                    {
                        // An outer line lies inside of the border. Across the road a line is wider along a diagonal.
                        var middle = border.Left == null ? LineWidth / 2f : border.Right == null ? -LineWidth / 2f : 0f;
                        var way = Math.Abs(side - border.GetOffset(distance) - middle);
                        return way < LineWidth / 2f - 0.05f ? true : way < LineWidth * 2f ? (bool?)null : false;
                    }));
                }
            }

            static bool? Combine(IEnumerable<bool?> answers)
            {
                var all = answers.ToArray();
                return all.Contains(true) ? true : all.Contains(null) ? null : false;
            }
        }
    }
}
