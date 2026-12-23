using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    internal static class TrafficFixture
    {
        public const float W = 3f;
        public const float Length = 60f;
        public const float LineWidth = 0.15f;
        public const LaneDirection F = LaneDirection.Forward;
        public const LaneDirection B = LaneDirection.Backward;

        // Lines --------------------
        public static Segment CreateLine(Vector2 from, Vector2 to) => CreateLine(new Node(from), to);

        public static Segment CreateLine(Node from, Vector2 to) => new(from, new Node(to));

        public static Segment CreateLine(float length = Length) => CreateLine(Vector2.Zero, new Vector2(length, 0f));

        // A quadratic curve.
        public static Segment CreateCurve(Node from, Vector2 corner, Node to)
        {
            var entry = new QuadraticBezierShaper().CreateEntry();
            entry.Values[ShaperValues.TargetSegmentLength] = 0.5f;
            entry.Handles.Add(new ControlHandle(corner));
            return new Segment(from, to, entry);
        }

        public static Segment CreateCurve(Vector2 from, Vector2 corner, Vector2 to) =>
            CreateCurve(new Node(from), corner, new Node(to));

        public static Avenue CreateAvenue(params LaneDirection[] lanes) => new(CreateLine(), W, lanes);

        // To the right of a direction.
        public static Vector2 GetRight(Vector2 way) => Vector2.Normalize(new Vector2(way.Y, -way.X));

        public static void CheckNear(Vector2 actual, Vector2 expected, float tolerance = 1e-3f) =>
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(tolerance), $"{actual} is not {expected}");

        // Tiles --------------------
        // A triangle on the ground.
        public readonly struct Tile
        {
            // Front
            public RoadMaterial Material { get; }
            public IReadOnlyList<DesignPoint> Corners { get; }
            // As it is seen from above.
            public float Area { get; }

            // Internal
            private readonly Vector2 _min;
            private readonly Vector2 _max;


            // Content
            private Tile(RoadMaterial material, DesignPoint[] corners)
            {
                (Material, Corners) = (material, corners);
                var positions = corners.Select(corner => corner.Position).ToArray();
                (_min, _max) = (positions.Aggregate(Vector2.Min), positions.Aggregate(Vector2.Max));
                var (one, other) = (positions[1] - positions[0], positions[2] - positions[0]);
                Area = (one.Y * other.X - one.X * other.Y) / 2f;
            }

            public static IEnumerable<Tile> Create(RoadFace face) => face.Triangles.Select(each =>
                new Tile(face.Material, new[] { face.Points[each.A], face.Points[each.B], face.Points[each.C] }));

            public static IEnumerable<Tile> Create(Element element) => StructureFixture.GetFaces(element).Select(face =>
                new Tile((RoadMaterial)face.Material, face.Vertices.Select((vertex, i) => new DesignPoint(
                    new Vector2(vertex.Position.X, vertex.Position.Z), face.UVs[i])).ToArray()));

            // Whether it can cover a place between two others.
            public bool IsNear(Vector2 from, Vector2 to)
            {
                var (min, max) = (Vector2.Min(from, to), Vector2.Max(from, to));
                return _min.X <= max.X && _max.X >= min.X && _min.Y <= max.Y && _max.Y >= min.Y;
            }

            // Only a triangle that is seen from above covers anything.
            public bool Covers(Vector2 point)
            {
                if (point != Vector2.Clamp(point, _min, _max)) return false;

                for (int i = 0; i < 3; i++)
                {
                    var (way, offset) = (
                        Corners[(i + 1) % 3].Position - Corners[i].Position, point - Corners[i].Position);
                    if (way.Y * offset.X - way.X * offset.Y < -1e-4f) return false;
                }

                return true;
            }
        }

        // Everything as it is drawn, in a single region.
        public static Tile[] GetTiles(this DesignManager designs) =>
            Draw(designs.Designs.Select(design => new RoadSheet(design, designs.GetNeighbors(design))).ToArray());

        // Without its neighbors.
        public static Tile[] GetTiles(this Design design) =>
            Draw(new[] { new RoadSheet(design, Array.Empty<Design>()) });

        private static Tile[] Draw(RoadSheet[] sheets)
        {
            var builder = new RoadBuilder(
                new Model(),
                sheets.Select(sheet => sheet.Design.Min).Aggregate(Vector2.Min) - Vector2.One,
                sheets.Select(sheet => sheet.Design.Max).Aggregate(Vector2.Max) + Vector2.One);
            builder.Draw(sheets);
            return Tile.Create(builder.Element).ToArray();
        }

        public static float GetArea(this IEnumerable<Tile> tiles, RoadMaterial material) =>
            tiles.Where(tile => tile.Material == material).Sum(tile => tile.Area);

        public static Tile[] GetNear(this IEnumerable<Tile> tiles, Vector2 from, Vector2 to) =>
            tiles.Where(tile => tile.IsNear(from, to)).ToArray();

        public static HashSet<RoadMaterial> Look(this IEnumerable<Tile> tiles, Vector2 point) =>
            tiles.Where(tile => tile.Covers(point)).Select(tile => tile.Material).ToHashSet();

        // Triangles without a width may lie either way.
        public static void CheckSeenFromAbove(IEnumerable<Tile> tiles)
        {
            foreach (var tile in tiles)
                Assert.That(tile.Area, Is.GreaterThan(-1e-3f), () =>
                    $"{tile.Material}: {string.Join(", ", tile.Corners)}");
        }

        // The pavement ends nowhere where it goes on right behind, so there is no gap that is too thin to be seen.
        public static void CheckWithoutGaps(DesignManager designs)
        {
            var pavement = designs.Designs.SelectMany(design => design.Pavement).ToArray();
            var ground = Area.Unite(pavement);
            var sides = ground.Triangles
                .SelectMany(each => new[] { (each.A, each.B), (each.B, each.C), (each.C, each.A) }).ToHashSet();

            foreach (var (a, b) in sides)
            {
                var (from, to) = (ground.Positions[a], ground.Positions[b]);
                if (sides.Contains((b, a)) || Vector2.Distance(from, to) < 0.02f) continue;
                var behind = (from + to) / 2f + GetRight(to - from) * 0.005f;
                Assert.That(pavement.Any(area => area.Contains(behind)), Is.False, () => $"{from} to {to}");
            }
        }

        // Answers --------------------
        // Near the edge of something nothing is known about it.
        public static bool? Combine(IEnumerable<bool?> answers)
        {
            var all = answers.ToArray();
            return all.Contains(true) ? true : all.Contains(null) ? null : false;
        }

        public static bool? IsBetween(float side, float left, float right, float margin = 0.05f) =>
            MathF.Abs(side - left) < margin || MathF.Abs(side - right) < margin ? null : left < side && side < right;

        // Across an Avenue --------------------
        // A part of the way across, with its right side. F and B are lanes, f and b is what is left of one behind its
        // end, and # is a hatching.
        public readonly struct Part
        {
            public readonly char Kind;
            public readonly float Right;

            public Part(char kind, float right) => (Kind, Right) = (kind, right);
        }

        // From the left side to the right one.
        public readonly struct Section
        {
            // Front
            public readonly float Left;
            public readonly Part[] Parts;
            public float Right => Parts.Length == 0 ? Left : Parts[^1].Right;


            // Content
            // Each part with its width. Those without one are left out.
            public Section(float left, params (char Kind, float Width)[] parts)
            {
                Left = left;
                var side = left;
                Parts = parts.Where(part => part.Width > 0f)
                    .Select(part => new Part(part.Kind, side += part.Width)).ToArray();
            }

            // The line on the left of a part, by the kinds of both that it lies between.
            public RoadMaterial? GetLine(int index)
            {
                if (index == 0 || index == Parts.Length) return RoadMaterial.White;
                var (left, right) = (Parts[index - 1].Kind, Parts[index].Kind);
                if (left == '#') return GetSolid(index - 1);
                if (right == '#') return GetSolid(index);
                if (char.ToUpper(left) != char.ToUpper(right)) return RoadMaterial.Yellow;
                return char.IsLower(left) && char.IsLower(right) ? null : RoadMaterial.WhiteDashed;
            }

            private bool IsSameWay(int hatch) =>
                char.ToUpper(Parts[hatch - 1].Kind) == char.ToUpper(Parts[hatch + 1].Kind);
            private RoadMaterial GetSolid(int hatch) => IsSameWay(hatch) ? RoadMaterial.White : RoadMaterial.Yellow;
            public RoadMaterial GetHatch(int index) =>
                IsSameWay(index) ? RoadMaterial.WhiteHatch : RoadMaterial.YellowHatch;

            public float GetSide(int index) => index == 0 ? Left : Parts[index - 1].Right;
        }

        // Asks at many places across the Avenue what lies there. Lines can lie across the way, so that they are a
        // little wider there.
        public static void CheckSection(
            Tile[] tiles, Section section, float shoulder, Func<float, Vector2> getPlace, string name)
        {
            var sides = Enumerable.Range(0, section.Parts.Length + 1).Select(section.GetSide)
                .SelectMany(side => new[] { side - LineWidth / 2f, side, side + LineWidth / 2f })
                .Concat(Enumerable.Range(0, 25).Select(i =>
                    section.Left - shoulder - 1f + (section.Right - section.Left + 2f * shoulder + 2f) * i / 24f));

            foreach (var side in sides)
            {
                var found = tiles.Look(getPlace(side));
                var isThere = section.Parts.Length > 0;
                Compare(RoadMaterial.Pavement,
                    isThere ? IsBetween(side, section.Left - shoulder, section.Right + shoulder) : false);

                foreach (var hatch in new[] { RoadMaterial.WhiteHatch, RoadMaterial.YellowHatch })
                    Compare(hatch, Combine(section.Parts.Select((part, i) =>
                        part.Kind == '#' && section.GetHatch(i) == hatch
                            ? IsBetween(side, section.GetSide(i), part.Right) : false)));

                // What has just started, or is about to end, can still count or not.
                if (section.Parts.Where((part, i) => part.Right - section.GetSide(i) < 0.01f
                    && MathF.Abs(side - part.Right) < LineWidth * 2f).Any()) continue;

                foreach (var line in new[] { RoadMaterial.White, RoadMaterial.WhiteDashed, RoadMaterial.Yellow })
                    Compare(line, !isThere ? false : Combine(Enumerable.Range(0, section.Parts.Length + 1).Select(i =>
                    {
                        if (section.GetLine(i) != line) return false;
                        // An outer line lies inside with its whole width.
                        var middle = section.GetSide(i)
                            + (i == 0 ? LineWidth / 2f : i == section.Parts.Length ? -LineWidth / 2f : 0f);
                        var way = MathF.Abs(side - middle);
                        return way < LineWidth / 2f - 0.05f ? true : way < LineWidth * 2f ? (bool?)null : false;
                    })));

                void Compare(RoadMaterial material, bool? expected)
                {
                    if (expected == null) return;
                    Assert.That(found.Contains(material), Is.EqualTo(expected), () =>
                        $"{material} at {name}, {side}, where there is {string.Join(", ", found)}");
                }
            }
        }

        // From 1 to 0 on the way from one place to another, softly at both ends.
        public static float Fade(float along, float from, float to)
        {
            var rate = Math.Clamp((along - from) / (to - from), 0f, 1f);
            return 1f - (3f - 2f * rate) * rate * rate;
        }
    }
}
