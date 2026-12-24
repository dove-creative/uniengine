using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.AreaFixture;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemPlanar")]
    [Category("PlanarArea")]
    public class PlanarAreaTests
    {
        private static Planar.Segment Connect(Vector2 from, Vector2 to) =>
            new(new Planar.Node(from), new Planar.Node(to));

        private static readonly Vector2[] _corners = { new(0f, 0f), new(6f, 0f), new(6f, 4f), new(0f, 4f) };

        // Outlines --------------------
        // Every segment can go either way, and all of them together as well.
        [Test]
        public void AnOutlineGoesEitherWay([Range(0, 15)] int turned, [Values] bool isReversed)
        {
            var sides = Enumerable.Range(0, 4).Select(i =>
            {
                var (from, to) = (_corners[i], _corners[(i + 1) % 4]);
                return (turned >> i & 1) == 0 ? Connect(from, to) : Connect(to, from);
            });
            var area = new Area((isReversed ? sides.Reverse() : sides).ToArray());

            Assert.That((area.Min, area.Max), Is.EqualTo((new Vector2(0f, 0f), new Vector2(6f, 4f))));
            Assert.That(area.Contains(new Vector2(1f, 3f)));
            foreach (var outside in new Vector2[] { new(-1f, 2f), new(7f, 2f), new(3f, 5f), new(3f, -1f) })
                Assert.That(area.Contains(outside), Is.False, $"{outside}");
            Assert.That(Area.Unite(area).GetArea(), Is.EqualTo(24f));
            Assert.That(area.FindFreeEdges(Array.Empty<Area>()).Select(edge => (edge.From, edge.To)),
                Is.EquivalentTo(new[] { (0f, 6f), (0f, 4f), (0f, 6f), (0f, 4f) }));
        }

        [Test]
        public void AnOutlineCanBeCurved()
        {
            var (from, to) = (new Planar.Node(new Vector2(-2f, 0f)), new Planar.Node(new Vector2(2f, 0f)));
            var entry = new QuadraticBezierShaper().CreateEntry();
            entry.Handles.Add(new Planar.ControlHandle(new Vector2(0f, 4f)));
            entry.Values[ShaperValues.TargetSegmentLength] = 0.1f;
            var curve = new Planar.Segment(from, to, entry);
            var area = new Area(new Planar.Segment(from, to), curve);

            // Two thirds of the box around it.
            Assert.That(Area.Unite(area).GetArea(), Is.EqualTo(4f * 2f * 2f / 3f).Within(0.01f));
            Assert.That((area.Contains(new Vector2(0f, 1.95f)), area.Contains(new Vector2(0f, 2.05f))),
                Is.EqualTo((true, false)));
            Assert.That((area.Contains(new Vector2(1.5f, 0.8f)), area.Contains(new Vector2(1.5f, 0.95f))),
                Is.EqualTo((true, false)));

            // It stays as it was made.
            to.Position = new Vector2(20f, 0f);
            Assert.That(area.Max.X, Is.EqualTo(2f));
        }

        // A loop alone is an outline, too.
        [Test]
        public void ASingleSegmentCanBeAnOutline()
        {
            var entry = new LegShaper().CreateEntry();
            entry.Values[ShaperValues.TargetSegmentLength] = 100f;
            foreach (var corner in _corners.Skip(1)) entry.Handles.Add(new Planar.ControlHandle(corner));
            var loop = new Planar.Segment(new Planar.Node(_corners[0]), new Planar.Node(_corners[0]), entry);

            Assert.That(Area.Unite(new Area(loop)).GetArea(), Is.EqualTo(24f));
        }

        // Only what lies on the side of most of the ground counts.
        [Test]
        public void AnOutlineCanCrossItself()
        {
            var area = CreateArea(new(0f, 0f), new(8f, 0f), new(8f, 6f), new(-2f, -2f), new(-2f, 0f));

            Assert.That(area.Contains(new Vector2(7f, 2f)));
            Assert.That(area.Contains(new Vector2(-1.5f, -0.5f)), Is.False);
            var mesh = Area.Unite(area);
            CheckMesh(mesh);
            // The long side comes through the lower one at 0.5, 0.
            Assert.That(mesh.GetArea(), Is.EqualTo(7.5f * 6f / 2f).Within(1e-3f));
            Assert.That((mesh.CountTriangles(new Vector2(7f, 2f)), mesh.CountTriangles(new Vector2(-1.5f, -0.5f))),
                Is.EqualTo((1, 0)));
        }

        [Test]
        public void OutlinesAreChecked()
        {
            var sides = Enumerable.Range(0, 4).Select(i => Connect(_corners[i], _corners[(i + 1) % 4])).ToArray();

            Assert.Throws<ArgumentNullException>(() => new Area(null));
            Assert.Throws<ArgumentNullException>(() => new Area(sides[0], null));
            Assert.Throws<ArgumentException>(() => new Area());
            Assert.Throws<ArgumentException>(() => new Area(sides.Take(3).ToArray()));
            Assert.Throws<ArgumentException>(() => new Area(sides[0], sides[2], sides[1], sides[3]));
            Assert.Throws<ArgumentException>(() => new Area(sides.Append(Connect(Vector2.One, Vector2.One)).ToArray()));
            Assert.Throws<ArgumentNullException>(() => new Area(sides).FindFreeEdges(null));
            foreach (var gap in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(
                    () => new Area(sides).FindFreeEdges(Array.Empty<Area>(), gap));
            Assert.Throws<ArgumentNullException>(() => Area.Unite((Area[])null));
            Assert.Throws<ArgumentNullException>(() => Area.Unite(null, Vector2.Zero, Vector2.One));
            Assert.Throws<ArgumentException>(() => Area.Unite(new[] { new Area(sides) }, Vector2.Zero, Vector2.UnitX));
        }

        // Free edges --------------------
        private static string[] Describe(Area area, params Area[] others) => area.FindFreeEdges(others).Select(edge =>
        {
            Assert.That(edge.Segment.TryGetPosition(new Location(edge.From), out var from));
            Assert.That(edge.Segment.TryGetPosition(new Location(edge.To), out var to));
            return $"{from.X:0.##},{from.Y:0.##} {to.X:0.##},{to.Y:0.##}";
        }).ToArray();

        // The box goes from 0, 0 to 6, 4, and the parts are seen from its lower side counterclockwise.
        [TestCase(2f, 3f, 4f, 6f, "0,0 6,0", "6,0 6,4", "6,4 4,4", "2,4 0,4", "0,4 0,0", Description = "Over a side")]
        [TestCase(5f, -1f, 9f, 2f, "0,0 5,0", "6,2 6,4", "6,4 0,4", "0,4 0,0", Description = "Over a corner")]
        [TestCase(6f, 1f, 9f, 3f, "0,0 6,0", "6,0 6,1", "6,3 6,4", "6,4 0,4", "0,4 0,0", Description = "Against it")]
        [TestCase(6.01f, 1f, 9f, 3f, "0,0 6,0", "6,0 6,1", "6,3 6,4", "6,4 0,4", "0,4 0,0", Description = "Nearly")]
        [TestCase(3f, 0f, 9f, 4f, "0,0 6,0", "6,4 0,4", "0,4 0,0", Description = "Along two sides")]
        [TestCase(7f, 0f, 9f, 4f, "0,0 6,0", "6,0 6,4", "6,4 0,4", "0,4 0,0", Description = "Beside it")]
        [TestCase(1f, 1f, 5f, 3f, "0,0 6,0", "6,0 6,4", "6,4 0,4", "0,4 0,0", Description = "Inside")]
        [TestCase(-1f, -1f, 9f, 9f, Description = "All around")]
        [TestCase(2f, -1f, 4f, 9f,
            "0,0 2,0", "4,0 6,0", "6,0 6,4", "6,4 4,4", "2,4 0,4", "0,4 0,0", Description = "Across")]
        public void AnEdgeIsFreeWhereNothingLiesBesideIt(
            float left, float bottom, float right, float top, params string[] parts) =>
            Assert.That(Describe(CreateArea(_corners), CreateBox(left, bottom, right, top)), Is.EquivalentTo(parts));

        // The distances are those of the segment, also when it goes around the other way.
        [Test]
        public void FreeEdgesAreMeasuredAlongTheirSegment()
        {
            var side = Connect(new Vector2(6f, 0f), new Vector2(0f, 0f));
            var area = new Area(side, Connect(_corners[0], _corners[3]), Connect(_corners[3], _corners[2]),
                Connect(_corners[2], _corners[1]));

            Assert.That(area.FindFreeEdges(new[] { CreateBox(1f, -2f, 3f, 1f) }).Where(edge => edge.Segment == side)
                .Select(edge => (edge.From, edge.To)), Is.EqualTo(new[] { (0f, 3f), (5f, 6f) }).Within(1e-4f));
        }

        // Several others count together, and the area itself does not.
        [Test]
        public void ManyAreasCanLieBesideAnEdge()
        {
            var area = CreateArea(_corners);
            Assert.That(Describe(area, CreateBox(1f, -2f, 3f, 1f), area, CreateBox(2f, -3f, 5f, 0f)),
                Is.EquivalentTo(new[] { "0,0 1,0", "5,0 6,0", "6,0 6,4", "6,4 0,4", "0,4 0,0" }));
        }

        // Union --------------------
        // Two boxes of 6 x 4, with the second one at another place.
        [TestCase(3f, 2f, 24f + 24f - 6f)]
        [TestCase(6f, 0f, 48f)]
        [TestCase(6f, 4f, 48f)]
        [TestCase(6f, 1.5f, 48f)]
        [TestCase(20f, 20f, 48f)]
        [TestCase(0f, 0f, 24f)]
        [TestCase(0f, 3f, 24f + 24f - 6f)]
        public void NothingIsThereTwice(float x, float y, float expected)
        {
            var mesh = Area.Unite(CreateArea(_corners), CreateBox(x, y, x + 6f, y + 4f));
            CheckMesh(mesh);
            Assert.That(mesh.GetArea(), Is.EqualTo(expected).Within(1e-3f));
        }

        // Next to nothing is not a gap, and no thin rest is left of it.
        [Test]
        public void AreasThatNearlyHaveTheSameSideAreOne([Values(0f, 1e-5f, -1e-5f, 1e-4f)] float offset)
        {
            // At an angle, where no coordinate is the same.
            var turn = Matrix3x2.CreateRotation(0.37f);
            var mesh = Area.Unite(CreateTurned(0f, 5f), CreateTurned(5f + offset, 9f));
            CheckMesh(mesh);
            Assert.That(mesh.GetArea(), Is.EqualTo(27f).Within(0.002f));
            if (offset <= 1e-5f) Assert.That(mesh.Triangles.Count, Is.LessThanOrEqualTo(6));

            Area CreateTurned(float left, float right) => CreateArea(
                new Vector2[] { new(left, 0f), new(right, 0f), new(right, 3f), new(left, 3f) }
                    .Select(corner => Vector2.Transform(corner, turn)).ToArray());
        }

        // Lines at a very small angle would cross each other again after each rounding, all along their way.
        [Test]
        public void AreasThatNearlyAreTheSameStaySimple()
        {
            var mesh = Area.Unite(
                CreateArea(new(-4.0288415f, 13.305583f), new(0.71072423f, 3.8814917f), new(-1.674646f, 13.867909f)),
                CreateArea(new(-4.028795f, 13.30554f), new(0.7107856f, 3.8814118f), new(-1.6747216f, 13.867879f)),
                CreateArea(new(-3.9604828f, 14.380676f), new(-3.1244957f, 10.225494f), new(10.993498f, -14.630581f)));
            CheckMesh(mesh);
            Assert.That(mesh.Triangles.Count, Is.LessThan(20));
        }

        // Each side passes both ends of the other one, one step of the grid away. Divided there, both would only take
        // the place of each other, again and again.
        [TestCase(1f)]
        [TestCase(4f)]
        [TestCase(1000f)]
        public void SidesThatPassEachOtherOneStepAwayAreDividedOnce(float height)
        {
            const float Step = 1f / 4096f;
            var left = CreateArea(new(-1f, 0f), new(0f, 0f), new(Step, height), new(-1f, height));
            var right = CreateArea(new(Step, 0f), new(1f, 0f), new(1f, height), new(0f, height));

            Assert.That(Area.Unite(left, right).GetArea(), Is.EqualTo(2f * height).Within(Step * height));
        }

        // Four sides around a yard, and one more thing in the yard.
        [Test]
        public void HolesStayOpen()
        {
            var mesh = Area.Unite(
                CreateBox(0f, 0f, 10f, 2f), CreateBox(8f, 0f, 10f, 10f), CreateBox(0f, 8f, 10f, 10f),
                CreateBox(0f, 0f, 2f, 10f), CreateBox(4f, 4f, 5f, 5f));
            CheckMesh(mesh);

            Assert.That(mesh.GetArea(), Is.EqualTo(100f - 36f + 1f).Within(1e-3f));
            foreach (var (position, count) in new (Vector2, int)[]
            {
                (new(1f, 5.1f), 1), (new(3f, 3.3f), 0), (new(4.4f, 4.7f), 1), (new(7f, 7.5f), 0), (new(9f, 9.2f), 1),
                (new(5.1f, 1f), 1), (new(6f, 5f), 0), (new(11f, 5f), 0),
            }) Assert.That(mesh.CountTriangles(position), Is.EqualTo(count), $"{position}");
        }

        [Test]
        public void SeveralHolesCanLieBesideEachOther()
        {
            // Bars from the left to the right and from the bottom to the top, with 12 holes between them.
            var bars = Enumerable.Range(0, 4).Select(i => CreateBox(0f, i * 3f, 13f, i * 3f + 1f))
                .Concat(Enumerable.Range(0, 5).Select(i => CreateBox(i * 3f, 0f, i * 3f + 1f, 10f))).ToArray();
            var mesh = Area.Unite(bars);
            CheckMesh(mesh);
            Assert.That(mesh.GetArea(), Is.EqualTo(13f * 10f - 12f * 4f).Within(1e-3f));
        }

        // Two areas that only have one point in common, seen from every direction. The way around one of them does not
        // go on around the other one.
        [Test]
        public void AreasCanTouchAtAPoint([Range(0, 330, 30)] int angle, [Values] bool isAtCorner)
        {
            var turn = Matrix3x2.CreateRotation(angle * MathF.PI / 180f);
            var lower = Turn(new(isAtCorner ? 0f : -2.7f, 0f), new(-2.7f, -1.7f), new(-1.8f, -1.7f), new(1.6f, 0f));
            var upper = Turn(new(0f, 0f), new(2.4f, 4.2f), new(2.1f, 6f), new(0.4f, 6f));

            var mesh = Area.Unite(CreateArea(lower), CreateArea(upper));
            CheckMesh(mesh);
            for (float x = -3f; x < 3f; x += 0.17f)
                for (float y = -2f; y < 6.5f; y += 0.19f)
                {
                    var place = Vector2.Transform(new Vector2(x, y), turn);
                    var outlines = new[] { lower, upper };
                    if (outlines.Min(outline => GetDistance(outline, place)) < 0.01f) continue;
                    Assert.That(mesh.CountTriangles(place),
                        Is.EqualTo(outlines.Count(outline => CountTurns(outline, place) == 1)), $"{x}, {y}");
                }

            Vector2[] Turn(params Vector2[] corners) =>
                corners.Select(corner => Vector2.Transform(corner, turn)).ToArray();
        }

        // Nothing at all, or nothing in the rectangle.
        [Test]
        public void AMeshCanBeEmpty()
        {
            Assert.That(Area.Unite().Triangles, Is.Empty);
            var mesh = Area.Unite(new[] { CreateArea(_corners) }, new Vector2(6f, 0f), new Vector2(9f, 4f));
            Assert.That((mesh.Triangles.Count, mesh.Positions.Count), Is.EqualTo((0, 0)));
        }

        // Rectangles --------------------
        // Both areas have a side that crosses the border at a very small angle, and these sides cross each other nearer
        // to the border than a step of the grid. What lies between them and the border stays free on both sides of it.
        [Test]
        public void NothingMovesOntoTheBorder()
        {
            const float Step = 1f / 4096f;
            // They cross at -300, 0.4.
            var areas = new[]
            {
                new Vector2[] { new(-1700f, -1f), new(1300f, 2f), new(1300f, 1000f), new(-1700f, 1000f) },
                new Vector2[] { new(-1900f, 2f), new(1100f, -1f), new(1100f, 1000f), new(-1900f, 1000f) },
            }.Select(corners => CreateArea(corners.Select(corner => corner * Step).ToArray())).ToArray();
            var above = Area.Unite(areas, new Vector2(-1f, 0f), new Vector2(1f, 1f));
            var below = Area.Unite(areas, new Vector2(-1f, -1f), new Vector2(1f, 0f));

            var covered = above.FindCovered(position => position.Y == 0f);
            Assert.That(covered, Is.EqualTo(below.FindCovered(position => position.Y == 0f)));
            Assert.That(covered.Select(part => (part.From.X / Step, part.To.X / Step)),
                Is.EqualTo(new[] { (-1700f, -700f), (100f, 1100f) }));
        }

        // A size that no float has exactly.
        [Test]
        public void NextToEachOtherRectanglesHaveTheSamePositions()
        {
            const float Size = 1.7f;
            var areas = new[]
            {
                CreateArea(new(0.3f, 0.2f), new(9.1f, 2.4f), new(8.3f, 6.1f), new(1.9f, 7.7f)),
                CreateArea(new(5.2f, 1.1f), new(12.7f, 4.9f), new(6.1f, 9.3f)),
                CreateArea(new(9.1f, 2.4f), new(8.3f, 6.1f), new(12.3f, 0.4f)),
            };
            var meshes = Enumerable.Range(0, 8).SelectMany(x => Enumerable.Range(0, 6).Select(y => (x, y)))
                .ToDictionary(each => each, each => Area.Unite(areas, new Vector2(each.x, each.y) * Size,
                    new Vector2(each.x + 1, each.y + 1) * Size));

            Assert.That(meshes.Values.Sum(mesh => mesh.GetArea()),
                Is.EqualTo(Area.Unite(areas).GetArea()).Within(0.01f));
            var shared = 0;
            foreach (var ((x, y), mesh) in meshes)
            {
                CheckMesh(mesh);
                foreach (var position in mesh.Positions)
                    Assert.That(position, Is.EqualTo(
                        Vector2.Clamp(position, new Vector2(x, y) * Size, new Vector2(x + 1, y + 1) * Size)));

                if (meshes.TryGetValue((x + 1, y), out var right))
                    Compare(mesh, right, position => position.X == (x + 1) * Size);
                if (meshes.TryGetValue((x, y + 1), out var above))
                    Compare(mesh, above, position => position.Y == (y + 1) * Size);
            }
            Assert.That(shared, Is.GreaterThan(40));

            void Compare(AreaMesh one, AreaMesh other, Func<Vector2, bool> isOnBorder)
            {
                var positions = one.Positions.Where(isOnBorder).ToArray();
                Assert.That(positions, Is.EquivalentTo(other.Positions.Where(isOnBorder)));
                shared += positions.Length;
            }
        }
    }
}
