using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using Segment = BlackThunder.GeoSystem.Geometry.Solid.Segment;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class StructureTests
    {
        private static readonly Section _post = Section.Rectangle(0.05f, 0.1f);
        private static readonly Section _rail = Section.Rectangle(0.03f, 0.08f);
        private static readonly Section _beam = new(
            new Vector2(-0.15f, -0.2f), new Vector2(0.15f, -0.2f), new Vector2(0.15f, -0.14f),
            new Vector2(-0.05f, -0.14f),
            new Vector2(-0.05f, 0.14f), new Vector2(0.15f, 0.14f), new Vector2(0.15f, 0.2f), new Vector2(-0.15f, 0.2f));


        // Content --------------------
        // Grids
        [Test]
        public void TwoLinesMakeAGrid()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(7f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            across.Divide(7);
            up.AddPoint(new Location(0.5f, isForward: false));

            var model = new Model();
            using var window = CreateGrid(model, (across, _rail), (up, _post));
            var (rails, posts) = (window.GetMeshes(across), window.GetMeshes(up));
            Assert.That((rails.Length, posts.Length, model.Elements.Count), Is.EqualTo((3, 8, 11)));

            // Both go on to the outer side of the bars that they end on.
            for (int i = 0; i < posts.Length; i++)
            {
                var (min, max) = GetBounds(posts[i]);
                CheckNear(min, new Vector3(i - 0.05f, -0.04f, -0.025f));
                CheckNear(max, new Vector3(i + 0.05f, 3.04f, 0.025f));
            }

            foreach (var (rail, height) in rails.Zip(new[] { 0f, 2.5f, 3f }))
            {
                var (min, max) = GetBounds(rail);
                CheckNear(min, new Vector3(-0.05f, height - 0.04f, -0.015f));
                CheckNear(max, new Vector3(7.05f, height + 0.04f, 0.015f));
            }

            foreach (var bar in model.Elements) CheckSolid(bar);
            Assert.That(posts.Select(GetVolume), Is.All.EqualTo(0.05f * 0.1f * 3.08f).Within(1e-5f));
            Assert.That(rails.Select(GetVolume), Is.All.EqualTo(0.03f * 0.08f * 7.1f).Within(1e-5f));
        }

        [Test]
        public void OneLineMakesOneBarWithASeamAtEachPoint()
        {
            using var line = CreateLine(new Vector3(1f, 2f, 3f), new Vector3(5f, 2f, 3f));
            line.Divide(4);
            using var beam = new Structure(new Model(), new BeamRule(_rail), line);

            var bar = beam.Blueprint.Shapes.Single().Element;
            CheckSolid(bar);
            Assert.That(GetVertices(bar).Select(vertex => MathF.Round(vertex.Position.X, 4)).Distinct(),
                Is.EquivalentTo(new[] { 1f, 2f, 3f, 4f, 5f }));
            Assert.That(bar.Polys.Count, Is.EqualTo(1));
            // A line along each corner of the section, and the four sides of every ring.
            Assert.That(bar.Polys[0].Segments.Count, Is.EqualTo(4 + 5 * 4));

            using var grid = CreateGrid(new Model(), (line, _rail));
            CheckLikeNew(beam, grid);
        }

        [Test]
        public void ThreeLinesMakeABarForEachCombination()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(2f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f)).AddPoints(1f, 2f);
            using var back = CreateLine(Vector3.Zero, new Vector3(0f, 0f, 2f));
            using var frame = CreateGrid(new Model(), (across, _rail), (up, _rail), (back, _rail));

            // 3 places across, 4 up and 2 back.
            Assert.That(frame.GetBars(across).Length, Is.EqualTo(4 * 2));
            Assert.That(frame.GetBars(up).Length, Is.EqualTo(3 * 2));
            Assert.That(frame.GetBars(back).Length, Is.EqualTo(3 * 4));

            var starts = frame.GetMeshes(back).Select(GetBounds)
                .Select(each => (each.Min + each.Max) / 2f)
                .Select(middle => (MathF.Round(middle.X, 3), MathF.Round(middle.Y, 3)));
            Assert.That(starts, Is.EqualTo(
                from x in new[] { 0f, 2f, 4f } from y in new[] { 0f, 1f, 2f, 3f } select (x, y)));
            foreach (var bar in frame.Model.Elements) CheckSolid(bar);
        }

        [Test]
        public void LinesWithoutBarsOnlyGivePlaces()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            across.Divide(4);
            using var fence = CreateGrid(new Model(), (across, null), (up, _post));

            Assert.That((fence.GetBars(across).Length, fence.GetBars(up).Length), Is.EqualTo((0, 5)));
            // Without a rail there is nothing to reach out to.
            Assert.That(GetBounds(fence.GetMeshes(up)[0]).Max.Y, Is.EqualTo(3f).Within(1e-5f));
        }

        [Test]
        public void OtherLinesCountFromTheirStart()
        {
            using var across = CreateLine(new Vector3(1f, 1f, 1f), new Vector3(3f, 1f, 1f));
            using var up = CreateLine(new Vector3(50f, 60f, 70f), new Vector3(50f, 62f, 70f));
            using var window = CreateGrid(new Model(), (across, _rail), (up, _rail));

            var bounds = window.Model.Elements.Select(GetBounds).ToArray();
            CheckNear(bounds.Select(each => each.Min).Aggregate(Vector3.Min), new Vector3(0.96f, 0.96f, 0.985f));
            CheckNear(bounds.Select(each => each.Max).Aggregate(Vector3.Max), new Vector3(3.04f, 3.04f, 1.015f));
        }

        [Test]
        public void BarsStandOnCornersOnlyWhenTheyAreWanted()
        {
            using var along = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 4f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            var post = new BeamRule(_post);
            using var fence = new Structure(new Model(), new GridRule(null, post), along, up);
            Assert.That(fence.Model.Elements.Count, Is.EqualTo(2));

            // A point that somebody added there is wanted.
            var point = along.AddPoint(new Location(4f));
            Assert.That(fence.Model.Elements.Count, Is.EqualTo(3));
            point.Dispose();
            Assert.That(fence.Model.Elements.Count, Is.EqualTo(2));

            fence.Blueprint.Rule = new GridRule(true, null, post);
            Assert.That(fence.Model.Elements.Count, Is.EqualTo(3));
        }

        [Test]
        public void SeamsCanBeChosen()
        {
            var nodes = new[] { new Node(), new Node(new Vector3(4f, 0f, 0f)), new Node(new Vector3(4f, 0f, 4f)) };
            using var line = CreateLine(nodes).AddPoints(1f, 2f);
            using var beam = new Structure(new Model(), new BeamRule(_rail), line);
            var bar = beam.Blueprint.Shapes.Single();
            Assert.That(CountRings(), Is.EqualTo(5));

            // The ends and corners always have one.
            bar.HasSeamAt = _ => false;
            Assert.That(CountRings(), Is.EqualTo(3));
            bar.HasSeamAt = point => point == line.Points[2];
            Assert.That(CountRings(), Is.EqualTo(4));
            CheckSolid(bar.Element);
            nodes[1].Position = new Vector3(4f, 0f, 1f);
            Assert.That(CountRings(), Is.EqualTo(4));
            bar.HasSeamAt = null;
            Assert.That(CountRings(), Is.EqualTo(5));
            CheckSolid(bar.Element);

            int CountRings() => GetVertices(bar.Element).Length / 4;
        }

        // Surfaces --------------------
        [Test]
        public void OpenSectionsMakeASurface()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(0f, 0f, 4f), new Vector3(4f, 0f, 4f)).AddPoints(2f);
            var section = Section.Open(new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(-0.5f, 1f));
            using var beam = new Structure(new Model(), new BeamRule(section), line);
            var bar = beam.Blueprint.Shapes.Single();

            // A wall on the right side and a roof, each with two triangles between two rings.
            Assert.That((GetVertices(bar.Element).Length, GetFaces(bar.Element).Length), Is.EqualTo((4 * 3, 3 * 2 * 2)));
            var borders = bar.Element.Polys.SelectMany(poly => poly.Edges).Where(edge => edge.IsBorder).ToArray();
            Assert.That(borders.Length, Is.EqualTo(2 * 2 + 2 * 3));

            // On the way from the first point to the last, the right side is the one to see.
            foreach (var face in GetFaces(bar.Element))
            {
                var corners = face.Vertices.Select(vertex => vertex.Position).ToArray();
                var normal = Vector3.Normalize(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]));
                var isRoof = corners.All(corner => MathF.Abs(corner.Y - 1f) < 1e-5f);
                var isFirstLeg = corners.All(corner => MathF.Abs(corner.X - 0.5f) < 1e-5f);

                CheckNear(normal, isRoof ? Vector3.UnitY : isFirstLeg ? Vector3.UnitX : -Vector3.UnitZ);
            }

            // It can become a closed one and an open one again.
            var before = Describe(bar.Element);
            bar.Section = _rail;
            CheckSolid(bar.Element);
            bar.Section = section;
            Assert.That(Describe(bar.Element), Is.EqualTo(before));
            bar.Corner = Corner.Block();
            Assert.That(bar.Element.Polys.Count, Is.EqualTo(3));
        }

        [Test]
        public void PanelsFillTheSpaceBetweenTwoLines()
        {
            var top = new Node(new Vector3(0f, 3f, 0f));
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 2f)).AddPoints(1f);
            using var up = CreateLine(new Node(), top);
            using var structure = new Structure(new Model(), new PanelRule(0.2f, 3), across, up);
            var panel = structure.Blueprint.Shapes.Single();
            Check(3f);

            // It stays the same mesh when the height changes.
            var element = panel.Element;
            top.Position = new Vector3(0f, 2f, 0f);
            Assert.That(structure.Blueprint.Shapes.Single().Element, Is.SameAs(element));
            Check(2f);
            top.Position = Vector3.Zero;
            Assert.That((structure.Blueprint.Shapes.Count, structure.Model.Elements.Count), Is.EqualTo((0, 0)));
            top.Position = new Vector3(0f, 1f, 0f);
            Check(1f);

            Assert.Throws<ArgumentException>(() => new Structure(structure.Model, new PanelRule(0.2f), across));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PanelRule(0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PanelRule(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PanelRule(1f, -1));

            void Check(float height)
            {
                var mesh = structure.Model.Elements.Single();
                CheckSolid(mesh);
                Assert.That(GetVolume(mesh), Is.EqualTo(6f * height * 0.2f).Within(1e-4f));
                Assert.That(GetBounds(mesh).Max.Y, Is.EqualTo(height).Within(1e-5f));
                CheckNear(GetBounds(mesh).Min, new Vector3(0f, 0f, -0.1f));
                Assert.That(GetFaces(mesh).Select(face => face.Material), Is.All.EqualTo(3));
                Assert.That(GetVertices(mesh).Length, Is.EqualTo(3 * 4));
            }
        }

        // Directions --------------------
        // An uneven section shows where its X and Y point to.
        private static readonly Section _uneven = new(
            Vector2.Zero, new Vector2(0.3f, 0f), new Vector2(0.3f, 0.1f), new Vector2(0f, 0.1f));

        [Test]
        public void SectionsFaceTheFrontOnEveryLine()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var window = CreateGrid(new Model(), (across, _uneven), (up, _uneven));

            // Seen from the front, where X goes right and Y up, the front is at -Z.
            foreach (var bar in window.Model.Elements)
            {
                Assert.That(GetBounds(bar).Min.Z, Is.EqualTo(-0.3f).Within(1e-5f));
                Assert.That(GetBounds(bar).Max.Z, Is.EqualTo(0f).Within(1e-5f));
            }

            Assert.That(GetBounds(window.GetMeshes(across)[0]).Max.Y, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(GetBounds(window.GetMeshes(up)[0]).Min.X, Is.EqualTo(-0.1f).Within(1e-5f));
        }

        [Test]
        public void ASingleBarHasItsTopWhereTheSegmentHasIt()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(0f, 0f, 5f));
            using var beam = new Structure(new Model(), new BeamRule(_uneven), line);
            CheckBounds(Vector3.Zero, new Vector3(0.3f, 0.1f, 5f));

            ((Segment)line.Segment).Up = -Vector3.UnitY;
            CheckBounds(new Vector3(-0.3f, -0.1f, 0f), new Vector3(0f, 0f, 5f));
            ((Segment)line.Segment).Up = Vector3.UnitX;
            CheckBounds(new Vector3(0f, -0.3f, 0f), new Vector3(0.1f, 0f, 5f));

            void CheckBounds(Vector3 min, Vector3 max)
            {
                var bounds = GetBounds(beam.Model.Elements[0]);
                CheckNear(bounds.Min, min);
                CheckNear(bounds.Max, max);
            }
        }

        [Test]
        public void PostsTurnWithABentLine()
        {
            using var along = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 4f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            along.Divide(4);
            using var fence = CreateGrid(new Model(), (along, null), (up, Section.Rectangle(0.2f, 0.1f)));

            var sizes = fence.GetMeshes(up).Select(bar => GetBounds(bar).Max - GetBounds(bar).Min).ToArray();
            CheckNear(sizes[1], new Vector3(0.1f, 3f, 0.2f));
            CheckNear(sizes[3], new Vector3(0.2f, 3f, 0.1f));
            // The one on the corner looks halfway between.
            CheckNear(sizes[2], new Vector3(0.3f / MathF.Sqrt(2f), 3f, 0.3f / MathF.Sqrt(2f)));
        }

        // Corners --------------------
        private static IEnumerable<Vector3[]> GetBentLines()
        {
            yield return new[] { Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 3f) };
            yield return new[] { Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(6f, 0f, -1f) };
            yield return new[] { Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(1f, 0f, 2.5f) };
            yield return new[]
                { Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 3f, 0f), new Vector3(4f, 3f, 5f) };
            yield return new[]
                { Vector3.Zero, new Vector3(2f, 1f, 0.5f), new Vector3(3f, -1f, 2f), new Vector3(6f, 2f, 1f) };
        }

        [TestCaseSource(nameof(GetBentLines))]
        public void MiteredBarsKeepTheirWidth(Vector3[] points)
        {
            using var line = CreateLine(points);
            line.Divide(5);
            using var beam = new Structure(new Model(), new BeamRule(_beam), line);
            var bar = beam.Model.Elements.Single();
            CheckSolid(bar);

            // Along each leg, every line of the bar is as far away from the path as the corner of the section.
            var distances = _beam.Outline.Select(point => point.Length()).ToArray();
            var rails = bar.Polys[0].Segments.Where(segment => segment.Edges.Count > 1).ToArray();
            Assert.That(rails.Length, Is.EqualTo(_beam.Outline.Count));

            foreach (var edge in rails.SelectMany(rail => rail.Edges))
            {
                var direction = Vector3.Normalize(edge.To.Position - edge.From.Position);
                var leg = Enumerable.Range(1, points.Length - 1).Single(i =>
                    Vector3.Cross(direction, Vector3.Normalize(points[i] - points[i - 1])).Length() < 1e-3f);
                var distance = Vector3.Cross(edge.From.Position - points[leg], direction).Length();

                Assert.That(distances.Min(each => MathF.Abs(each - distance)), Is.LessThan(1e-3f));
            }
        }

        [TestCaseSource(nameof(GetBentLines))]
        public void MiteredBarsAreAsLargeAsTheirLine(Vector3[] points)
        {
            using var line = CreateLine(points);
            line.Divide(5);
            using var beam = new Structure(new Model(), new BeamRule(Section.Rectangle(0.3f, 0.2f)), line);

            // What an even section has too much outside of a corner, it lacks inside.
            Assert.That(GetVolume(beam.Model.Elements[0]), Is.EqualTo(0.06f * line.Length).Within(0.1f).Percent);
        }

        [Test]
        public void ABlockOfASquareCornerIsABox()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 3f));
            var rule = new BeamRule(Section.Rectangle(0.3f, 0.4f), Corner.Block(0.05f));
            using var beam = new Structure(new Model(), rule, line);
            var bar = beam.Model.Elements.Single();
            CheckSolid(bar);

            // The first bar, the block and the second bar do not touch each other.
            Assert.That(bar.Polys.Count, Is.EqualTo(3));
            var sizes = bar.Polys.Select(poly => poly.Vertices.Select(vertex => vertex.Position).ToArray())
                .Select(points => points.Aggregate(Vector3.Max) - points.Aggregate(Vector3.Min)).ToArray();
            CheckNear(sizes[0], new Vector3(3.8f, 0.4f, 0.3f));
            CheckNear(sizes[1], new Vector3(0.4f, 0.5f, 0.4f));
            CheckNear(sizes[2], new Vector3(0.3f, 0.4f, 2.8f));
            Assert.That(GetVolume(bar), Is.EqualTo(0.12f * 6.6f + 0.4f * 0.5f * 0.4f).Within(1e-4f));
        }

        [TestCaseSource(nameof(GetBentLines))]
        public void BlocksFillTheirCorners(Vector3[] points)
        {
            using var line = CreateLine(points);
            line.Divide(5);
            var rule = new BeamRule(Section.Rectangle(0.3f, 0.2f), Corner.Block());
            using var beam = new Structure(new Model(), rule, line);
            var bar = beam.Model.Elements.Single();

            CheckSolid(bar);
            Assert.That(bar.Polys.Count, Is.EqualTo(2 * points.Length - 3));
            // A bar of the same width fits exactly, unless the turn lies askew to the section.
            var isPlanar = points.All(point => point.Y == 0f);
            if (isPlanar) Assert.That(GetVolume(bar), Is.EqualTo(0.06f * line.Length).Within(0.1f).Percent);
            else Assert.That(GetVolume(bar), Is.GreaterThan(0f));
        }

        [Test]
        public void EachCornerCanBeDifferent()
        {
            var nodes = new[] { new Vector3(0f), new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 3f), new Vector3(8f, 0f, 3f) }
                .Select(point => new Node(point)).ToArray();
            using var line = CreateLine(nodes);
            using var beam = new Structure(new Model(), new BeamRule(Section.Rectangle(0.3f, 0.2f)), line);
            var shape = beam.Blueprint.Shapes[0];
            var (first, second) = (line.Points[1], line.Points[2]);
            var reports = 0;
            beam.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            shape.SetCorner(second, Corner.Block());
            CheckSolid(shape.Element);
            Assert.That((shape.Element.Polys.Count, reports), Is.EqualTo((3, 1)));
            // One Poly goes around the first corner, and another one is only the last leg.
            CheckNear(GetSizes()[2], new Vector3(4.15f, 0.2f, 3f));
            CheckNear(GetSizes()[1], new Vector3(3.85f, 0.2f, 0.3f));
            Assert.That(GetVolume(shape.Element), Is.EqualTo(0.06f * line.Length).Within(0.1f).Percent);

            shape.Corner = Corner.Block(0.1f);
            Assert.That(shape.Element.Polys.Count, Is.EqualTo(5));
            shape.SetCorner(first, Corner.Mitered);
            Assert.That(shape.Element.Polys.Count, Is.EqualTo(3));
            // The block with its own setting has no margin.
            Assert.That(GetHeights(), Is.All.EqualTo(0.2f));

            // The setting waits until the line has the corner again.
            nodes[1].Position = new Vector3(4f, 0f, 3f);
            nodes[0].Position = new Vector3(0f, 0f, 3f);
            nodes[0].Position = Vector3.Zero;
            nodes[1].Position = new Vector3(4f, 0f, 0f);
            Assert.That(shape.Element.Polys.Count, Is.EqualTo(3));

            shape.SetCorner(second, null);
            Assert.That(GetHeights(), Is.EquivalentTo(new[] { 0.2f, 0.4f, 0.2f }));
            shape.SetCorner(first, null);
            Assert.That(shape.Element.Polys.Count, Is.EqualTo(5));
            Assert.Throws<ArgumentNullException>(() => shape.SetCorner(null, Corner.Mitered));
            Assert.Throws<ArgumentException>(() =>
                shape.SetCorner(CreateLine(Vector3.Zero, Vector3.One).Points[0], Corner.Mitered));

            float[] GetHeights() => GetSizes().Select(size => MathF.Round(size.Y, 4)).ToArray();

            Vector3[] GetSizes() => shape.Element.Polys
                .Select(poly => poly.Vertices.Select(vertex => vertex.Position).ToArray())
                .Select(points => points.Aggregate(Vector3.Max) - points.Aggregate(Vector3.Min))
                .OrderBy(size => size.X).ToArray();
        }

        [Test]
        public void BlocksWithoutRoomBetweenThemHaveNoBar()
        {
            using var line = CreateLine(
                Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 0.2f), new Vector3(8f, 0f, 0.2f));
            var rule = new BeamRule(Section.Rectangle(0.3f, 0.3f), Corner.Block());
            using var beam = new Structure(new Model(), rule, line);

            CheckSolid(beam.Model.Elements[0]);
            Assert.That(beam.Model.Elements[0].Polys.Count, Is.EqualTo(4));
        }

        [Test]
        public void SharpTurnsStayFinite()
        {
            var end = new Node(new Vector3(0f, 0f, 1f));
            using var line = CreateLine(new Node(), new Node(new Vector3(4f, 0f, 0f)), end);
            line.Divide(6);
            using var beam = new Structure(new Model(), new BeamRule(Section.Rectangle(0.3f, 0.2f)), line);
            var shape = beam.Blueprint.Shapes[0];

            foreach (var corner in new[] { Corner.Mitered, Corner.Block(0.1f) })
                foreach (var depth in new[] { 0.1f, 0.001f, 0f })
                {
                    (shape.Corner, end.Position) = (corner, new Vector3(0f, 0f, depth));
                    CheckSolid(shape.Element);
                    Assert.That(GetBounds(shape.Element).Max.Length(), Is.LessThan(20f));
                }
        }

        // Changes --------------------
        [Test]
        public void OnlyTheBarsOnAPointFollowIt()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(7f, 0f, 0f)).AddPoints(2f, 5f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var fence = CreateGrid(new Model(), (across, null), (up, _post));
            var posts = fence.GetMeshes(up);
            var changed = new List<int>();
            for (int i = 0; i < posts.Length; i++)
            {
                var index = i;
                posts[i].EventHub.Connect(this).OnUpdated(() => changed.Add(index));
            }

            ((ActualPoint)across.Points[1]).Location = new Location(3f);
            Assert.That(changed, Is.EqualTo(new[] { 1 }));
            Assert.That(fence.GetMeshes(up), Is.EqualTo(posts));
            Assert.That(GetBounds(posts[1]).Min.X, Is.EqualTo(2.95f).Within(1e-5f));
        }

        [Test]
        public void BarsStayAsLongAsTheirPoints()
        {
            var end = new Node(new Vector3(6f, 0f, 0f));
            using var across = CreateLine(new Node(), end).AddPoints(1f, 2f, 3f, 4f, 5f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var fence = CreateGrid(new Model(), (across, _rail), (up, _post));
            var (rails, posts) = (fence.GetMeshes(across), fence.GetMeshes(up));
            var vertex = GetVertices(posts[0])[0];

            // One of the points becomes the end.
            end.Position = new Vector3(3f, 0f, 0f);
            Assert.That(fence.GetMeshes(up), Is.EqualTo(posts.Take(4)));
            Assert.That(posts.Select(post => post.IsDisposed), Is.EqualTo(new[] { false, false, false, false, true, true, true }));
            Assert.That(fence.GetMeshes(across), Is.EqualTo(rails));
            Assert.That(vertex.IsDisposed, Is.False);

            end.Position = new Vector3(4.5f, 0f, 0f);
            Assert.That(fence.GetMeshes(up).Length, Is.EqualTo(6));
            Assert.That(fence.GetMeshes(up).Take(4), Is.EqualTo(posts.Take(4)));
        }

        [Test]
        public void TheModelReportsEachChangeOnce()
        {
            var corner = new Node();
            var (right, top) = (new Node(new Vector3(4f, 0f, 0f)), new Node(new Vector3(0f, 3f, 0f)));
            using var across = CreateLine(corner, right);
            using var up = CreateLine(corner, top);
            across.Divide(4);
            var model = new Model();
            using var window = CreateGrid(model, (across, _rail), (up, _post));
            var reports = 0;
            model.EventHub.Connect(this).OnUpdated(() => reports++);

            // This Node belongs to both lines.
            corner.Position = new Vector3(0.5f, 0.2f, 0f);
            Assert.That(reports, Is.EqualTo(1));

            var point = up.AddPoint(new Location(1f));
            Assert.That(reports, Is.EqualTo(2));
            point.Location = new Location(2f);
            Assert.That(reports, Is.EqualTo(3));
            point.Dispose();
            Assert.That(reports, Is.EqualTo(4));

            using (window.Edit())
            {
                foreach (var rail in window.GetBars(across)) (rail.Section, rail.Material) = (_beam, 2);
                right.Position = new Vector3(9f, 0f, 0f);
                across.AddPoints(3f);
                Assert.That(reports, Is.EqualTo(4));
            }

            Assert.That(reports, Is.EqualTo(5));
            window.Dispose();
            Assert.That(reports, Is.EqualTo(6));
            Assert.DoesNotThrow(() => right.Position = Vector3.One);
            Assert.That(reports, Is.EqualTo(6));
        }

        [Test]
        public void TheModelReportsOnceWhenNoBarStays()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            across.Divide(4);
            var end = (Node)across.Segment.To;
            var model = new Model();
            using var fence = CreateGrid(model, (across, null), (up, _post));
            var reports = 0;
            model.EventHub.Connect(this).OnUpdated(() => reports++);

            end.Position = Vector3.Zero;
            Assert.That((model.Elements.Count, reports), Is.EqualTo((0, 1)));
            end.Position = new Vector3(4f, 0f, 0f);
            Assert.That((model.Elements.Count, reports), Is.EqualTo((5, 2)));
            fence.Blueprint.Rule = new GridRule(null, null);
            Assert.That((model.Elements.Count, reports), Is.EqualTo((0, 3)));
        }

        [Test]
        public void AMeshCanTellSomebodyWhoMovesALine()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var other = CreateLine(Vector3.UnitY, new Vector3(4f, 1f, 0f));
            using var beams = new Structure(new Model(), new BeamRule(_rail), line, other);
            var (mesh, follower) = (beams.Blueprint.Shapes[0].Element, beams.Blueprint.Shapes[1].Element);
            mesh.EventHub.Connect(this).OnUpdated(() =>
                ((Node)other.Segment.To).Position = new Vector3(line.Length, 1f, 0f));

            ((Node)line.Segment.To).Position = new Vector3(6f, 0f, 0f);
            Assert.That(GetBounds(mesh).Max.X, Is.EqualTo(6f));
            Assert.That(GetBounds(follower).Max.X, Is.EqualTo(6f));
        }

        [Test]
        public void BarsComeBackWhenTheLineHasALengthAgain()
        {
            var end = new Node();
            using var across = CreateLine(new Node(), end);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var window = CreateGrid(new Model(), (across, _rail), (up, _post));
            var rails = window.GetMeshes(across);
            Assert.That(window.Model.Elements.SelectMany(element => element.Polys), Is.Empty);

            // The rails have been there without a mesh, but there was no place for a post.
            end.Position = new Vector3(2f, 0f, 0f);
            Assert.That(window.GetMeshes(across), Is.EqualTo(rails));
            Assert.That(window.Model.Elements.Count(element => element.Polys.Count > 0), Is.EqualTo(4));

            end.Position = Vector3.Zero;
            Assert.That(window.Model.Elements.SelectMany(element => element.Polys), Is.Empty);
        }

        [Test]
        public void SettingsKeepTheMesh()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 3f));
            using var beam = new Structure(new Model(), new BeamRule(_rail), line);
            var shape = beam.Blueprint.Shapes[0];
            var bar = shape.Element;

            shape.Material = 3;
            Assert.That(GetFaces(bar).Select(face => face.Material), Is.All.EqualTo(3));
            shape.Corner = Corner.Block();
            Assert.That(bar.Polys.Count, Is.EqualTo(3));
            shape.Section = _beam;
            Assert.That(GetFaces(bar).Select(face => face.Material), Is.All.EqualTo(3));
            (shape.StartReach, shape.EndReach) = (1f, 2f);
            Assert.That((GetBounds(bar).Min.X, GetBounds(bar).Max.Z), Is.EqualTo((-1f, 5f)));

            Assert.That(shape.Element, Is.SameAs(bar));
            CheckSolid(bar);
        }

        [Test]
        public void AMeshThatWasRemovedIsMadeAgain()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var beam = new Structure(new Model(), new BeamRule(_rail), line);

            beam.Model.Elements[0].Dispose();
            line.Divide(2);
            CheckSolid(beam.Model.Elements.Single());
            Assert.That(beam.Blueprint.Shapes[0].Element, Is.SameAs(beam.Model.Elements[0]));
        }

        [Test]
        public void TheNextUpdateUndoesAnEditOfABar(
            [Values(
                "Weld", "MoveVertex", "SplitVertex", "MergeVertices", "SplitEdge", "TurnDiagonal", "Smooth",
                "AddVertex", "AddFace", "RemoveVertex", "RemoveFace", "RemoveSegment")] string edit,
            [Values] bool isOpen)
        {
            var end = new Node(new Vector3(6f, 0f, 0f));
            using var across = CreateLine(new Node(), end);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            across.Divide(3);
            up.Divide(3);
            var section = Section.Rectangle(0.2f, 0.1f);
            using var window = CreateGrid(new Model(), (across, section), (up, section));
            var (bars, bar) = (window.Model.Elements.ToArray(), window.GetMeshes(across)[1]);
            var others = bars.Where(each => each != bar).ToArray();
            var vertices = others.SelectMany(GetVertices).ToArray();
            var reports = 0;

            // The structure can also change while the edit is still open.
            using (isOpen ? bar.Edit() : null)
            {
                EditBar(bar, edit);
                window.Model.EventHub.Connect(this).OnUpdated(() => reports++);
                end.Position = new Vector3(7f, 0f, 0f);
            }

            CheckBars();
            Assert.That(window.Model.Elements, Is.EqualTo(bars));
            Assert.That(others.SelectMany(GetVertices), Is.EqualTo(vertices));

            // From now on the bar is only moved, like the others.
            vertices = GetVertices(bar);
            end.Position = new Vector3(8f, 0f, 0f);
            CheckBars();
            Assert.That(GetVertices(bar), Is.EqualTo(vertices));
            Assert.That(reports, Is.EqualTo(2));

            across.AddPoints(1f);
            CheckBars();

            void CheckBars()
            {
                using var model = new Model();
                CheckLikeNew(window, CreateGrid(model, (across, section), (up, section)));
            }
        }

        private static void EditBar(Element bar, string edit)
        {
            var (vertex, face) = (GetVertices(bar)[0], GetFaces(bar)[0]);

            if (edit == "Weld") bar.Weld(0.11f);
            if (edit == "MoveVertex") vertex.Move(Vector3.One);
            if (edit == "SplitVertex") vertex.Split(vertex.Faces[0]);
            if (edit == "MergeVertices")
                vertex.Merge(GetVertices(bar).MaxBy(each => Vector3.Distance(each.Position, vertex.Position)));
            if (edit == "SplitEdge") face.Edges[0].Split();
            if (edit == "TurnDiagonal") TurnDiagonal(face.Edges.Single(edge => edge.IsSmooth));
            if (edit == "Smooth") bar.Smooth(180f);
            if (edit == "AddVertex") bar.CreateVertex(Vector3.One);
            if (edit == "AddFace") bar.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            if (edit == "RemoveVertex") vertex.Dispose();
            if (edit == "RemoveFace") face.Dispose();
            if (edit == "RemoveSegment") bar.Polys[0].Segments[0].Dispose();

            // As many parts as before, and only the Edge between the two Faces is another one.
            void TurnDiagonal(Edge diagonal)
            {
                var (from, to) = (diagonal.From, diagonal.To);
                var sides = diagonal.Faces.Select(side => side.Vertices.Single(each => each != from && each != to))
                    .ToArray();

                using (bar.Edit())
                {
                    diagonal.Dispose();
                    bar.CreateFace(sides[0], from, sides[1]);
                    bar.CreateFace(sides[1], to, sides[0]);
                }
            }
        }

        [Test]
        public void PolysThatWereTakenOffABarAreMadeAgain([Values] bool isReplaced)
        {
            var end = new Node(new Vector3(4f, 0f, 3f));
            using var line = CreateLine(new Node(), new Node(new Vector3(4f, 0f, 0f)), end);
            var rule = new BeamRule(_rail, Corner.Block());
            using var beam = new Structure(new Model(), rule, line);
            var bar = beam.Blueprint.Shapes[0].Element;

            var taken = bar.Split(bar.Polys[2]);
            var mesh = Describe(taken);
            // The bar looks complete with a copy in that place, but the structure does not know the copy.
            if (isReplaced) bar.Merge(beam.Model.CreateElement(taken.Save()));
            end.Position = new Vector3(4f, 0f, 5f);

            // What was taken does not belong to the structure any more.
            Assert.That(Describe(taken), Is.EqualTo(mesh));
            taken.Dispose();
            CheckLikeNew(beam, new Structure(new Model(), rule, line));
        }

        [Test]
        public void ABarCanBeFilledTwiceDuringAnEdit()
        {
            var end = new Node(new Vector3(6f, 0f, 0f));
            using var line = CreateLine(new Node(), end);
            using var beam = new Structure(new Model(), new BeamRule(_rail), line);
            var shape = beam.Blueprint.Shapes[0];

            using (shape.Element.Edit())
            {
                shape.Element.CreateVertex(Vector3.One);
                end.Position = new Vector3(7f, 0f, 0f);
                shape.Section = _beam;
            }

            CheckLikeNew(beam, new Structure(new Model(), new BeamRule(_beam), line));
        }

        [Test]
        public void StructuresCanShareLinesAndAModel()
        {
            var model = new Model();
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var window = CreateGrid(model, (across, _rail), (up, _post));
            var beam = new Structure(model, new BeamRule(_beam), across);
            Assert.That(model.Elements.Count, Is.EqualTo(5));

            beam.Dispose();
            across.Divide(2);
            Assert.That(model.Elements.Count, Is.EqualTo(5));
        }

        // Lifetime --------------------
        [Test]
        public void StructuresEndWithAnythingTheyFollow()
        {
            foreach (var target in new[] { "Structure", "Line", "Segment", "Node", "Model" })
            {
                var end = new Node(new Vector3(0f, 3f, 0f));
                var segment = new Segment(new Node(), end);
                var (across, up) = (CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)), new Line(segment));
                var model = new Model();
                var window = CreateGrid(model, (across, _rail), (up, _post));
                var bars = model.Elements.ToArray();

                if (target == "Structure") window.Dispose();
                if (target == "Line") up.Dispose();
                if (target == "Segment") segment.Dispose();
                if (target == "Node") end.Dispose();
                if (target == "Model") model.Dispose();

                if (target == "Node")
                {
                    // A Node only leaves the segment, which can get another one.
                    Assert.That(window.IsDisposed || segment.IsDisposed, Is.False);
                    Assert.That(model.Elements.SelectMany(element => element.Polys), Is.Empty);
                    segment.ConnectNode(ConnectionSide.To, new Node(new Vector3(0f, 2f, 0f)));
                    Assert.That(model.Elements.Count(element => element.Polys.Count > 0), Is.EqualTo(4));
                    continue;
                }

                Assert.That(window.IsDisposed && window.Blueprint.IsDisposed, Is.True, target);
                Assert.That(bars.Select(bar => bar.IsDisposed), Is.All.True, target);
                Assert.That(model.Elements, Is.Empty, target);
                Assert.That(across.IsDisposed, Is.False, target);
                Assert.DoesNotThrow(() => across.Divide(2), target);
                Assert.That(model.Elements, Is.Empty, target);
            }
        }

        [Test]
        public void InvalidStructuresAreRejected()
        {
            var (model, rule) = (new Model(), new BeamRule(_rail));
            var lines = Enumerable.Range(1, 4).Select(i => CreateLine(Vector3.Zero, Vector3.UnitX * i)).ToArray();

            Assert.Throws<ArgumentNullException>(() => new Structure(null, rule, lines[0]));
            Assert.Throws<ArgumentNullException>(() => new Structure(model, null, lines[0]));
            Assert.Throws<ArgumentNullException>(() => new Structure(model, rule, (Line[])null));
            Assert.Throws<ArgumentException>(() => new Structure(model, rule));
            Assert.Throws<ArgumentException>(() => new Structure(model, rule, lines[0], lines[0]));
            Assert.Throws<ArgumentException>(() => new Structure(model, rule, lines[0], null));
            Assert.Throws<ArgumentException>(() => new Structure(model, new GridRule(rule), lines[0], lines[1]));
            Assert.Throws<ArgumentException>(() => new GridRule(rule, rule, rule, rule));
            Assert.Throws<ArgumentException>(() => new GridRule());
            Assert.Throws<ArgumentNullException>(() => new BeamRule(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BeamRule(_rail, material: -1));
            Assert.That(model.Elements, Is.Empty);

            using var structure = new Structure(model, rule, lines);
            Assert.That(model.Elements.Count, Is.EqualTo(4));
            var shape = structure.Blueprint.Shapes[0];
            Assert.Throws<ArgumentNullException>(() => shape.Section = null);
            Assert.Throws<ArgumentNullException>(() => shape.Corner = null);
            Assert.Throws<ArgumentOutOfRangeException>(() => shape.Material = -1);
            Assert.Throws<ArgumentOutOfRangeException>(() => shape.EndReach = -1f);
            Assert.Throws<ArgumentOutOfRangeException>(() => shape.StartReach = float.NaN);
            Assert.Throws<ArgumentOutOfRangeException>(() => Corner.Block(-0.1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Corner.Block(float.NaN));
            shape.Dispose();
            Assert.Throws<ObjectDisposedException>(() => shape.Material = 1);

            lines[1].Dispose();
            Assert.Throws<ArgumentException>(() => new Structure(model, rule, lines[0], lines[1]));
            model.Dispose();
            Assert.Throws<ObjectDisposedException>(() => new Structure(model, rule, lines[0]));
        }

        private static Structure CreateGrid(Model model, params (Line Line, Section Section)[] lines) => new(
            model,
            new GridRule(lines.Select(each => each.Section == null ? null : new BeamRule(each.Section)).ToArray()),
            lines.Select(each => each.Line).ToArray());
    }
}
