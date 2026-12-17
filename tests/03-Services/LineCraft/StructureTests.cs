using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class StructureTests
    {
        private static readonly Section _post = Section.Rectangle(0.05f, 0.1f);
        private static readonly Section _rail = Section.Rectangle(0.03f, 0.08f);


        // Content --------------------
        // Bars
        [Test]
        public void TwoAxesMakeAGrid()
        {
            using var across = CreateAxis(Vector3.Zero, new Vector3(7f, 0f, 0f));
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (across.Marks, across.Section) = (Marks.Cells(7), _rail);
            (up.Marks, up.Section) = (Marks.At(new Location(0.5f, isForward: false)), _post);

            var model = new Model();
            using var window = new Structure(model, across, up);

            var (rails, posts) = (window.GetBars(across), window.GetBars(up));
            Assert.That((rails.Count, posts.Count, model.Elements.Count), Is.EqualTo((3, 8, 11)));

            // Both go on to the outer side of the bars that they end on.
            for (int i = 0; i < posts.Count; i++)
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
        public void OneAxisMakesOneBarWithASeamAtEachMark()
        {
            using var axis = CreateAxis(new Vector3(1f, 2f, 3f), new Vector3(5f, 2f, 3f));
            (axis.Marks, axis.Section) = (Marks.Cells(4), _rail);
            using var beam = new Structure(new Model(), axis);

            var bar = beam.GetBars(axis).Single();
            CheckSolid(bar);
            Assert.That(GetVertices(bar).Select(vertex => MathF.Round(vertex.Position.X, 4)).Distinct(),
                Is.EquivalentTo(new[] { 1f, 2f, 3f, 4f, 5f }));
            Assert.That(bar.Polys.Count, Is.EqualTo(1));
            // A line along each corner of the section, and the four sides of every ring.
            Assert.That(bar.Polys[0].Segments.Count, Is.EqualTo(4 + 5 * 4));
        }

        [Test]
        public void ThreeAxesMakeABarForEachCombination()
        {
            using var across = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var back = CreateAxis(Vector3.Zero, new Vector3(0f, 0f, 2f));
            (across.Marks, across.Section) = (Marks.Cells(2), _rail);
            (up.Marks, up.Section) = (Marks.Cells(3), _rail);
            back.Section = _rail;
            using var frame = new Structure(new Model(), across, up, back);

            // 3 places across, 4 up and 2 back.
            Assert.That(frame.GetBars(across).Count, Is.EqualTo(4 * 2));
            Assert.That(frame.GetBars(up).Count, Is.EqualTo(3 * 2));
            Assert.That(frame.GetBars(back).Count, Is.EqualTo(3 * 4));

            var starts = frame.GetBars(back).Select(bar => GetBounds(bar))
                .Select(each => (each.Min + each.Max) / 2f)
                .Select(middle => (MathF.Round(middle.X, 3), MathF.Round(middle.Y, 3)));
            Assert.That(starts, Is.EqualTo(
                from x in new[] { 0f, 2f, 4f } from y in new[] { 0f, 1f, 2f, 3f } select (x, y)));
            foreach (var bar in frame.Model.Elements) CheckSolid(bar);
        }

        [Test]
        public void AxesWithoutASectionOnlyGivePlaces()
        {
            using var across = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (across.Marks, up.Section) = (Marks.Cells(4), _post);
            using var fence = new Structure(new Model(), across, up);

            Assert.That((fence.GetBars(across).Count, fence.GetBars(up).Count), Is.EqualTo((0, 5)));
            // Without a rail there is nothing to reach out to.
            Assert.That(GetBounds(fence.GetBars(up)[0]).Max.Y, Is.EqualTo(3f).Within(1e-5f));

            across.Section = _rail;
            Assert.That(fence.GetBars(across).Count, Is.EqualTo(2));
            Assert.That(GetBounds(fence.GetBars(up)[0]).Max.Y, Is.EqualTo(3.04f).Within(1e-5f));

            across.Section = null;
            Assert.That(fence.Model.Elements.Count, Is.EqualTo(5));
        }

        [Test]
        public void OtherAxesCountFromTheirStart()
        {
            using var across = CreateAxis(new Vector3(1f, 1f, 1f), new Vector3(3f, 1f, 1f));
            using var up = CreateAxis(new Vector3(50f, 60f, 70f), new Vector3(50f, 62f, 70f));
            (across.Section, up.Section) = (_rail, _rail);
            using var window = new Structure(new Model(), across, up);

            var bounds = window.Model.Elements.Select(GetBounds).ToArray();
            CheckNear(bounds.Select(each => each.Min).Aggregate(Vector3.Min), new Vector3(0.96f, 0.96f, 0.985f));
            CheckNear(bounds.Select(each => each.Max).Aggregate(Vector3.Max), new Vector3(3.04f, 3.04f, 1.015f));
        }

        // Directions --------------------
        // An uneven section shows where its X and Y point to.
        [Test]
        public void SectionsFaceTheFrontOnEveryAxis()
        {
            var section = new Section(
                Vector2.Zero, new Vector2(0.3f, 0f), new Vector2(0.3f, 0.1f), new Vector2(0f, 0.1f));
            using var across = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (across.Section, up.Section) = (section, section);
            using var window = new Structure(new Model(), across, up);

            // Seen from the front, where X goes right and Y up, the front is at -Z.
            foreach (var bar in window.Model.Elements)
            {
                Assert.That(GetBounds(bar).Min.Z, Is.EqualTo(-0.3f).Within(1e-5f));
                Assert.That(GetBounds(bar).Max.Z, Is.EqualTo(0f).Within(1e-5f));
            }

            Assert.That(GetBounds(window.GetBars(across)[0]).Max.Y, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(GetBounds(window.GetBars(up)[0]).Min.X, Is.EqualTo(-0.1f).Within(1e-5f));
        }

        [Test]
        public void ASingleBarStandsUpright()
        {
            using var axis = CreateAxis(Vector3.Zero, new Vector3(0f, 0f, 5f));
            axis.Section = new Section(
                Vector2.Zero, new Vector2(0.3f, 0f), new Vector2(0.3f, 0.1f), new Vector2(0f, 0.1f));
            using var beam = new Structure(new Model(), axis);

            var (min, max) = GetBounds(beam.GetBars(axis)[0]);
            CheckNear(min, Vector3.Zero);
            CheckNear(max, new Vector3(0.3f, 0.1f, 5f));
        }

        [Test]
        public void PostsTurnWithABentAxis()
        {
            using var along = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 4f));
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (along.Marks, up.Section) = (Marks.Cells(4), Section.Rectangle(0.2f, 0.1f));
            using var fence = new Structure(new Model(), along, up);

            var sizes = fence.GetBars(up).Select(bar => GetBounds(bar).Max - GetBounds(bar).Min).ToArray();
            CheckNear(sizes[1], new Vector3(0.1f, 3f, 0.2f));
            CheckNear(sizes[3], new Vector3(0.2f, 3f, 0.1f));
            // The one on the corner looks halfway between.
            CheckNear(sizes[2], new Vector3(0.3f / MathF.Sqrt(2f), 3f, 0.3f / MathF.Sqrt(2f)));
        }

        // Corners --------------------
        private static readonly Section _beam = new(
            new Vector2(-0.15f, -0.2f), new Vector2(0.15f, -0.2f), new Vector2(0.15f, -0.14f),
            new Vector2(-0.05f, -0.14f),
            new Vector2(-0.05f, 0.14f), new Vector2(0.15f, 0.14f), new Vector2(0.15f, 0.2f), new Vector2(-0.15f, 0.2f));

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
        public void MiteredBarsKeepTheirWidth(Vector3[] line)
        {
            using var axis = CreateAxis(line);
            (axis.Marks, axis.Section) = (Marks.Cells(5), _beam);
            using var beam = new Structure(new Model(), axis);
            var bar = beam.GetBars(axis).Single();
            CheckSolid(bar);

            // Along each leg, every line of the bar is as far away from the axis as the corner of the section.
            var distances = _beam.Outline.Select(point => point.Length()).ToArray();
            var rails = bar.Polys[0].Segments.Where(segment => segment.Edges.Count > 1).ToArray();
            Assert.That(rails.Length, Is.EqualTo(_beam.Outline.Count));

            foreach (var edge in rails.SelectMany(rail => rail.Edges))
            {
                var direction = Vector3.Normalize(edge.To.Position - edge.From.Position);
                var leg = Enumerable.Range(1, line.Length - 1).Single(i =>
                    Vector3.Cross(direction, Vector3.Normalize(line[i] - line[i - 1])).Length() < 1e-3f);
                var distance = Vector3.Cross(edge.From.Position - line[leg], direction).Length();

                Assert.That(distances.Min(each => MathF.Abs(each - distance)), Is.LessThan(1e-3f));
            }
        }

        [TestCaseSource(nameof(GetBentLines))]
        public void MiteredBarsAreAsLargeAsTheirAxis(Vector3[] line)
        {
            using var axis = CreateAxis(line);
            (axis.Marks, axis.Section) = (Marks.Cells(5), Section.Rectangle(0.3f, 0.2f));
            using var beam = new Structure(new Model(), axis);

            // What an even section has too much outside of a corner, it lacks inside.
            Assert.That(GetVolume(beam.GetBars(axis)[0]), Is.EqualTo(0.06f * axis.Length).Within(0.1f).Percent);
        }

        [Test]
        public void ABlockOfASquareCornerIsABox()
        {
            using var axis = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 3f));
            (axis.Section, axis.Corner) = (Section.Rectangle(0.3f, 0.4f), Corner.Block(0.05f));
            using var beam = new Structure(new Model(), axis);
            var bar = beam.GetBars(axis).Single();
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
        public void BlocksFillTheirCorners(Vector3[] line)
        {
            using var axis = CreateAxis(line);
            (axis.Marks, axis.Section, axis.Corner) = (Marks.Cells(5), Section.Rectangle(0.3f, 0.2f), Corner.Block());
            using var beam = new Structure(new Model(), axis);
            var bar = beam.GetBars(axis).Single();

            CheckSolid(bar);
            Assert.That(bar.Polys.Count, Is.EqualTo(2 * line.Length - 3));
            // A bar of the same width fits exactly, unless the turn lies askew to the section.
            var isPlanar = line.All(point => point.Y == 0f);
            if (isPlanar) Assert.That(GetVolume(bar), Is.EqualTo(0.06f * axis.Length).Within(0.1f).Percent);
            else Assert.That(GetVolume(bar), Is.GreaterThan(0f));
        }

        [Test]
        public void BlocksWithoutRoomBetweenThemHaveNoBar()
        {
            using var axis = CreateAxis(
                Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 0.2f), new Vector3(8f, 0f, 0.2f));
            (axis.Section, axis.Corner) = (Section.Rectangle(0.3f, 0.3f), Corner.Block());
            using var beam = new Structure(new Model(), axis);

            CheckSolid(beam.GetBars(axis)[0]);
            Assert.That(beam.GetBars(axis)[0].Polys.Count, Is.EqualTo(4));
        }

        [Test]
        public void SharpTurnsStayFinite()
        {
            var end = new Node(new Vector3(0f, 0f, 1f));
            using var axis = CreateAxis(new Node(), new Node(new Vector3(4f, 0f, 0f)), end);
            (axis.Marks, axis.Section) = (Marks.Cells(6), Section.Rectangle(0.3f, 0.2f));
            using var beam = new Structure(new Model(), axis);

            foreach (var corner in new[] { Corner.Mitered, Corner.Block(0.1f) })
                foreach (var depth in new[] { 0.1f, 0.001f, 0f })
                {
                    (axis.Corner, end.Position) = (corner, new Vector3(0f, 0f, depth));
                    CheckSolid(beam.GetBars(axis)[0]);
                    Assert.That(GetBounds(beam.GetBars(axis)[0]).Max.Length(), Is.LessThan(20f));
                }
        }

        // Changes --------------------
        [Test]
        public void OnlyTheBarsOnAMarkFollowIt()
        {
            using var across = CreateAxis(Vector3.Zero, new Vector3(7f, 0f, 0f));
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (across.Marks, up.Section) = (Marks.At(new Location(2f), new Location(5f)), _post);
            using var fence = new Structure(new Model(), across, up);
            var posts = fence.GetBars(up);
            var changed = new List<int>();
            for (int i = 0; i < posts.Count; i++)
            {
                var index = i;
                posts[i].EventHub.Connect(this).OnUpdated(() => changed.Add(index));
            }

            across.Marks = Marks.At(new Location(3f), new Location(5f));
            Assert.That(changed, Is.EqualTo(new[] { 1 }));
            Assert.That(fence.GetBars(up), Is.EqualTo(posts));
            Assert.That(GetBounds(posts[1]).Min.X, Is.EqualTo(2.95f).Within(1e-5f));
        }

        [Test]
        public void BarsStayAsLongAsThereAreEnoughMarks()
        {
            var end = new Node(new Vector3(4f, 0f, 0f));
            using var across = CreateAxis(new Node(), end);
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (across.Marks, across.Section, up.Section) = (Marks.Spacing(1f), _rail, _post);
            using var fence = new Structure(new Model(), across, up);
            var (rails, posts) = (fence.GetBars(across), fence.GetBars(up));
            var vertex = GetVertices(posts[0])[0];

            end.Position = new Vector3(6f, 0f, 0f);
            Assert.That(fence.GetBars(up).Count, Is.EqualTo(7));
            Assert.That(fence.GetBars(up).Take(5), Is.EqualTo(posts));
            Assert.That(fence.GetBars(across), Is.EqualTo(rails));
            Assert.That(vertex.IsDisposed, Is.False);

            end.Position = new Vector3(2f, 0f, 0f);
            Assert.That(fence.GetBars(up), Is.EqualTo(posts.Take(3)));
            Assert.That(posts.Select(post => post.IsDisposed), Is.EqualTo(new[] { false, false, false, true, true }));
        }

        [Test]
        public void TheModelReportsEachMoveOnce()
        {
            var corner = new Node();
            var (right, top) = (new Node(new Vector3(4f, 0f, 0f)), new Node(new Vector3(0f, 3f, 0f)));
            using var across = CreateAxis(corner, right);
            using var up = CreateAxis(corner, top);
            (across.Marks, across.Section, up.Section) = (Marks.Spacing(1f), _rail, _post);
            var model = new Model();
            using var window = new Structure(model, across, up);
            var reports = 0;
            model.EventHub.Connect(this).OnUpdated(() => reports++);

            // This Node belongs to both axes.
            corner.Position = new Vector3(0.5f, 0.2f, 0f);
            Assert.That(reports, Is.EqualTo(1));

            right.Position = new Vector3(9f, 0f, 0f);
            Assert.That(reports, Is.EqualTo(2));
            right.Position = new Vector3(3f, 0f, 0f);
            Assert.That(reports, Is.EqualTo(3));
        }

        [Test]
        public void BarsComeBackWhenTheAxisHasALengthAgain()
        {
            var end = new Node();
            using var across = CreateAxis(new Node(), end);
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (across.Section, up.Section) = (_rail, _post);
            using var window = new Structure(new Model(), across, up);
            Assert.That(window.Model.Elements, Is.Empty);

            end.Position = new Vector3(2f, 0f, 0f);
            Assert.That(window.Model.Elements.Count, Is.EqualTo(4));

            end.Position = Vector3.Zero;
            Assert.That(window.Model.Elements, Is.Empty);
        }

        [Test]
        public void StyleChangesKeepTheBars()
        {
            using var axis = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 3f));
            axis.Section = _rail;
            using var beam = new Structure(new Model(), axis);
            var bar = beam.GetBars(axis)[0];

            axis.Material = 3;
            Assert.That(GetFaces(bar).Select(face => face.Material), Is.All.EqualTo(3));
            axis.Corner = Corner.Block();
            Assert.That(bar.Polys.Count, Is.EqualTo(3));
            axis.Section = _beam;
            Assert.That(GetFaces(bar).Select(face => face.Material), Is.All.EqualTo(3));

            Assert.That(beam.GetBars(axis), Is.EqualTo(new[] { bar }));
            CheckSolid(bar);
        }

        [Test]
        public void ABarThatWasRemovedIsMadeAgain()
        {
            using var axis = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f));
            axis.Section = _rail;
            using var beam = new Structure(new Model(), axis);

            beam.GetBars(axis)[0].Dispose();
            axis.Marks = Marks.Cells(2);
            CheckSolid(beam.GetBars(axis).Single());
        }

        [Test]
        public void TheNextUpdateUndoesAnEditOfABar(
            [Values(
                "Weld", "MoveVertex", "SplitVertex", "MergeVertices", "SplitEdge", "TurnDiagonal", "Smooth",
                "AddVertex", "AddFace", "RemoveVertex", "RemoveFace", "RemoveSegment")] string edit,
            [Values] bool isOpen)
        {
            var end = new Node(new Vector3(6f, 0f, 0f));
            using var across = CreateAxis(new Node(), end);
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (across.Marks, across.Section) = (Marks.Cells(3), Section.Rectangle(0.2f, 0.1f));
            (up.Marks, up.Section) = (across.Marks, across.Section);
            using var window = new Structure(new Model(), across, up);
            var (bars, bar) = (window.Model.Elements.ToArray(), window.GetBars(across)[1]);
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

            CheckBars(window);
            Assert.That(window.Model.Elements, Is.EqualTo(bars));
            Assert.That(others.SelectMany(GetVertices), Is.EqualTo(vertices));

            // From now on the bar is only moved, like the others.
            vertices = GetVertices(bar);
            end.Position = new Vector3(8f, 0f, 0f);
            CheckBars(window);
            Assert.That(GetVertices(bar), Is.EqualTo(vertices));
            Assert.That(reports, Is.EqualTo(2));

            across.Marks = Marks.Cells(4);
            CheckBars(window);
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
            using var axis = CreateAxis(new Node(), new Node(new Vector3(4f, 0f, 0f)), end);
            (axis.Section, axis.Corner) = (_rail, Corner.Block());
            using var beam = new Structure(new Model(), axis);
            var bar = beam.GetBars(axis)[0];

            var taken = bar.Split(bar.Polys[2]);
            var mesh = Describe(taken);
            // The bar looks complete with a copy in that place, but the structure does not know the copy.
            if (isReplaced) bar.Merge(beam.Model.CreateElement(taken.Save()));
            end.Position = new Vector3(4f, 0f, 5f);

            CheckBars(beam);
            // It does not belong to the structure any more.
            Assert.That(Describe(taken), Is.EqualTo(mesh));
        }

        [Test]
        public void ABarCanBeFilledTwiceDuringAnEdit()
        {
            var end = new Node(new Vector3(6f, 0f, 0f));
            using var axis = CreateAxis(new Node(), end);
            axis.Section = _rail;
            using var beam = new Structure(new Model(), axis);
            var bar = beam.GetBars(axis)[0];

            using (bar.Edit())
            {
                bar.CreateVertex(Vector3.One);
                end.Position = new Vector3(7f, 0f, 0f);
                axis.Section = _beam;
            }

            CheckBars(beam);
        }

        // Whatever happened to the bars, they look like those of a structure that is made now.
        private static void CheckBars(Structure structure)
        {
            using var model = new Model();
            var expected = new Structure(model, structure.Axes.ToArray());

            foreach (var axis in structure.Axes)
            {
                Assert.That(structure.GetBars(axis).Count, Is.EqualTo(expected.GetBars(axis).Count));

                foreach (var (bar, other) in structure.GetBars(axis).Zip(expected.GetBars(axis)))
                {
                    Assert.That(Describe(bar), Is.EqualTo(Describe(other)));
                    Assert.That(CountParts(bar), Is.EqualTo(CountParts(other)));
                }
            }

            static (int Polys, int Vertices, int Segments) CountParts(Element bar) =>
                (bar.Polys.Count, GetVertices(bar).Length, bar.Polys.Sum(poly => poly.Segments.Count));
        }

        [Test]
        public void StructuresCanShareAxesAndAModel()
        {
            var model = new Model();
            using var across = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateAxis(Vector3.Zero, new Vector3(0f, 3f, 0f));
            (across.Section, up.Section) = (_rail, _post);
            using var window = new Structure(model, across, up);
            var beam = new Structure(model, across);
            Assert.That(model.Elements.Count, Is.EqualTo(5));

            beam.Dispose();
            across.Marks = Marks.Cells(2);
            Assert.That(model.Elements.Count, Is.EqualTo(5));
        }

        // Lifetime --------------------
        [Test]
        public void StructuresEndWithAnythingTheyFollow()
        {
            foreach (var target in new[] { "Structure", "Axis", "Path", "Node", "Model" })
            {
                var end = new Node(new Vector3(0f, 3f, 0f));
                var path = new LinearSegment(new Node(), end);
                var (across, up) = (CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f)), new Axis(path));
                (across.Section, up.Section) = (_rail, _post);
                var model = new Model();
                var window = new Structure(model, across, up);
                var bars = model.Elements.ToArray();

                if (target == "Structure") window.Dispose();
                if (target == "Axis") up.Dispose();
                if (target == "Path") path.Dispose();
                if (target == "Node") end.Dispose();
                if (target == "Model") model.Dispose();

                if (target == "Node")
                {
                    // A Node only leaves the path, which can get another one.
                    Assert.That(window.IsDisposed || path.IsDisposed, Is.False);
                    Assert.That(model.Elements.Count, Is.Zero);
                    path.ConnectNode(ConnectionSide.To, new Node(new Vector3(0f, 2f, 0f)));
                    Assert.That(model.Elements.Count, Is.EqualTo(4));
                    continue;
                }

                Assert.That(window.IsDisposed, Is.True, target);
                Assert.That(bars.Select(bar => bar.IsDisposed), Is.All.True, target);
                Assert.That(model.Elements, Is.Empty, target);
                Assert.That(across.IsDisposed, Is.False, target);
                Assert.DoesNotThrow(() => across.Marks = Marks.Cells(2), target);
                Assert.That(model.Elements, Is.Empty, target);
            }
        }

        [Test]
        public void InvalidStructuresAreRejected()
        {
            var model = new Model();
            var axes = Enumerable.Range(1, 4).Select(i => CreateAxis(Vector3.Zero, Vector3.UnitX * i)).ToArray();

            Assert.Throws<ArgumentNullException>(() => new Structure(null, axes[0]));
            Assert.Throws<ArgumentNullException>(() => new Structure(model, null));
            Assert.Throws<ArgumentException>(() => new Structure(model));
            Assert.Throws<ArgumentException>(() => new Structure(model, axes));
            Assert.Throws<ArgumentException>(() => new Structure(model, axes[0], axes[0]));
            Assert.Throws<ArgumentException>(() => new Structure(model, axes[0], null));

            using var structure = new Structure(model, axes[0]);
            Assert.Throws<ArgumentException>(() => structure.GetBars(axes[1]));
            axes[1].Dispose();
            Assert.Throws<ArgumentException>(() => new Structure(model, axes[0], axes[1]));
            model.Dispose();
            Assert.Throws<ObjectDisposedException>(() => new Structure(model, axes[0]));
        }
    }
}
