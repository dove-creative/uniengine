using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class SdlRuleTests
    {
        // Both examples are those of the document.
        private const string Molding = @"
            DEFINE model  AS [(0, 0), (1, 0), (1, 1), (2, 1), (2, 2), (0, 2)]
            DEFINE deco   AS 'models/deco.fbx'
            DEFINE corner AS 'models/pillar.fbx'

            SHAPE model m FROM baseline
            DIVIDE m FROM baseline.points
            PLACE deco   AT (0, 1) FROM m.points p WHERE p IS NOT stop    -- between the pillars
            PLACE corner AT (0, 0) FROM p WHERE p IS stop                 -- at both ends and on each turn
        ";
        private const string Window = @"
            DEFINE h    AS baselines['horizontal']
            DEFINE v    AS baselines['vertical']
            DEFINE beam AS square(0.1)
            DEFINE wt   AS blueprints['window_top']
            DEFINE wb   AS blueprints['window_bottom']

            SHAPE beam m FROM h, v
            DIVIDE m
                FROM h.points x, v.points y
                DROP x.index % 2 != 0 AND y.index BETWEEN 1 AND last    -- every other post ends at the rail

            FILL wb AT y.index BETWEEN first AND 1 FROM m    -- below the rail
            FILL wt AT y.index BETWEEN 1 AND last FROM m     -- above the rail
        ";
        // What the other lattices start with.
        private const string Names = @"
            DEFINE h AS baselines['horizontal']
            DEFINE v AS baselines['vertical']
            DEFINE beam AS square(0.1)
            DEFINE pane AS blueprints['pane']
            SHAPE beam m FROM h, v
        ";
        private static readonly Rule _nothing = new CodeRule(_ => { });


        // Names --------------------
        [Test]
        public void ANameMeansWhatItWasGivenToLast()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(1f);
            using var structure = new Structure(new Model(), new SdlRule(@"
                DEFINE s AS square(0.2)
                SHAPE s m FROM baseline
                DEFINE s AS square(0.6)
                SHAPE s m FROM baseline
                DIVIDE m FROM baseline.points"), line);
            var bars = GetAllBars(structure.Blueprint).ToArray();

            Assert.That(
                bars.Select(bar => bar.Section.Outline.Max(point => point.X)), Is.EqualTo(new[] { 0.1f, 0.3f }));
            Assert.That(bars.Select(bar => CountRings(bar, 4)), Is.EqualTo(new[] { 2, 3 }));
        }

        // One line --------------------
        [Test]
        public void ASingleLineGetsAMeshAndProps()
        {
            var nodes = new[] { new Node(), new Node(new Vector3(6f, 0f, 0f)), new Node(new Vector3(6f, 0f, -4f)) };
            using var line = CreateLine(nodes).AddPoints(1f, 3f);
            using var structure = new Structure(new Model(), new SdlRule(Molding), line);
            var bar = GetAllBars(structure.Blueprint).Single();

            Assert.That(bar.Line, Is.SameAs(line));
            Assert.That(CountRings(bar, 6), Is.EqualTo(5));
            CheckProps(
                structure, ("models/deco.fbx", 1f), ("models/deco.fbx", 3f), ("models/pillar.fbx", 0f),
                ("models/pillar.fbx", 6f), ("models/pillar.fbx", 10f));

            // Up the section, at the side of the line.
            var deco = GetProp(structure, line.Points[1]);
            CheckNear(deco.Position, new Vector3(1f, 1f, 0f));
            CheckTurn(deco, Vector3.UnitX, Vector3.UnitY);
            CheckTurn(GetProp(structure, line.Points[3]), Vector3.Normalize(new Vector3(1f, 0f, -1f)), Vector3.UnitY);
            CheckTurn(GetProp(structure, line.Points[4]), -Vector3.UnitZ, Vector3.UnitY);

            // The same props follow their points, and others come and go with them.
            var props = structure.Props.ToArray();
            nodes[1].Position = new Vector3(6f, 1f, 0f);
            Assert.That(structure.Props, Is.EqualTo(props));
            var added = line.AddPoint(new Location(2f));
            Assert.That((structure.Props.Count, CountRings(bar, 6)), Is.EqualTo((6, 6)));
            added.Dispose();
            Assert.That(structure.Props, Is.EqualTo(props));

            // The corner was a stop because the line turned there.
            nodes[1].Position = new Vector3(6f, 0f, 0f);
            nodes[2].Position = new Vector3(10f, 0f, 0f);
            CheckProps(
                structure, ("models/deco.fbx", 1f), ("models/deco.fbx", 3f), ("models/pillar.fbx", 0f),
                ("models/pillar.fbx", 10f));
        }

        [Test]
        public void OnlyChosenPointsDivideAMesh()
        {
            const string start = "DEFINE s AS square(1) DEFINE d AS 'd' SHAPE s m FROM baseline ";
            using var line = CreateLine(Vector3.Zero, new Vector3(6f, 0f, 0f)).AddPoints(1f, 2f, 3f, 4f);

            // The points of a mesh are counted without those that do not divide it.
            Check("", 2, 0f, 6f);
            Check("DIVIDE m FROM baseline.points", 6, 0f, 1f, 2f, 3f, 4f, 6f);
            Check("DIVIDE m FROM baseline.points p WHERE p.index % 2 = 0", 4, 0f, 2f, 4f, 6f);
            Check("DIVIDE m FROM baseline.points p WHERE p.index > 1 AND p.index < 4", 4, 0f, 2f, 3f, 6f);
            Check(
                "DIVIDE m FROM baseline.points p WHERE p.index = 1 DIVIDE m FROM p WHERE p.index = 3",
                4, 0f, 1f, 3f, 6f);

            void Check(string sentences, int rings, params float[] places)
            {
                using var structure = new Structure(
                    new Model(), new SdlRule(start + sentences + " PLACE d AT (0, 0) FROM m.points"), line);
                Assert.That(CountRings(GetAllBars(structure.Blueprint).Single(), 4), Is.EqualTo(rings));
                CheckProps(structure, places.Select(place => ("d", place)).ToArray());
            }
        }

        // Where a section lies, seen from the start of the line: X to the right and Y upward.
        [Test]
        public void SectionsLieAsTheyAreDrawn()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(0f, 0f, 5f));
            using var structure = new Structure(new Model(), new SdlRule(
                "DEFINE s AS [(1, 1), (3, 1), (3, 2), (1, 2), (1, 1)] SHAPE s FROM baseline"), line);
            var bar = GetAllBars(structure.Blueprint).Single().Element;

            Assert.That(GetBounds(bar), Is.EqualTo((new Vector3(1f, 1f, 0f), new Vector3(3f, 2f, 5f))));
            CheckSolid(bar);
            Assert.That(GetVolume(bar), Is.EqualTo(10f).Within(1e-4f));
        }

        // Lattices --------------------
        [Test]
        public void AWindowHasPostsRailsAndPanes()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(7f, 0f, 0f)).AddPoints(1f, 2f, 3f, 4f, 5f, 6f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f)).AddPoints(2f);
            var rules = new Dictionary<string, Rule>
            {
                ["window_top"] = new PanelRule(0.02f, 1),
                ["window_bottom"] = new PanelRule(0.02f, 2),
            };
            using var structure = new Structure(
                new Model(), new SdlRule(Window, rules), ("horizontal", across), ("vertical", up));
            var lattice = structure.Blueprint.Children.Single();

            CheckBars(
                lattice,
                "0,0-7,0", "0,2-7,2", "0,3-7,3",
                "0,0-0,3", "1,0-1,2", "2,0-2,3", "3,0-3,2", "4,0-4,3", "5,0-5,2", "6,0-6,3", "7,0-7,3");
            CheckFills(
                lattice,
                "0,0-1,2", "1,0-2,2", "2,0-3,2", "3,0-4,2", "4,0-5,2", "5,0-6,2", "6,0-7,2",
                "0,2-2,3", "2,2-4,3", "4,2-6,3", "6,2-7,3");

            // The ends fill the corners of the frame, and where a post is cut it only touches the rail.
            Assert.That(GetBounds(GetBar(lattice, "2,0-2,3").Element).Min.Y, Is.EqualTo(-0.05f).Within(1e-5f));
            Assert.That(GetBounds(GetBar(lattice, "2,0-2,3").Element).Max.Y, Is.EqualTo(3.05f).Within(1e-5f));
            Assert.That(GetBounds(GetBar(lattice, "1,0-1,2").Element).Min.Y, Is.EqualTo(-0.05f).Within(1e-5f));
            Assert.That(GetBounds(GetBar(lattice, "1,0-1,2").Element).Max.Y, Is.EqualTo(2f).Within(1e-5f));

            foreach (var element in structure.Model.Elements) CheckSolid(element);
            var panes = GetAllBars(structure.Blueprint).Where(bar => bar.Material > 0).ToArray();
            Assert.That(panes.Count(pane => pane.Material == 1), Is.EqualTo(4));
            Assert.That(panes.Sum(pane => GetVolume(pane.Element)), Is.EqualTo(7f * 3f * 0.02f).Within(1e-4f));
        }

        // A lattice with the points 0 to 4 across and 0 to 2 upward.
        [TestCase("", "0,0-4,0 0,2-4,2 0,0-0,2 4,0-4,2")]
        [TestCase("DIVIDE m FROM h.points", "0,0-4,0 0,2-4,2 0,0-0,2 1,0-1,2 2,0-2,2 3,0-3,2 4,0-4,2")]
        [TestCase("DIVIDE m FROM v.points", "0,0-4,0 0,1-4,1 0,2-4,2 0,0-0,2 4,0-4,2")]
        [TestCase("DIVIDE m FROM h.points x WHERE x.index % 2 = 0 DIVIDE m FROM v.points",
            "0,0-4,0 0,1-4,1 0,2-4,2 0,0-0,2 2,0-2,2 4,0-4,2")]
        [TestCase("DIVIDE m FROM h.points x WHERE x.index BETWEEN 1 AND 2",
            "0,0-4,0 0,2-4,2 0,0-0,2 1,0-1,2 2,0-2,2 4,0-4,2")]
        [TestCase("DIVIDE m FROM h.points x WHERE 1 < x.index <= last",
            "0,0-4,0 0,2-4,2 0,0-0,2 2,0-2,2 3,0-3,2 4,0-4,2")]
        [TestCase("DIVIDE m FROM h.points x WHERE 1 < x.index",
            "0,0-4,0 0,2-4,2 0,0-0,2 2,0-2,2 3,0-3,2 4,0-4,2")]
        [TestCase(Both + "DROP x.index % 2 != 0 AND y.index BETWEEN 1 AND 2",
            "0,0-4,0 0,1-4,1 0,2-4,2 0,0-0,2 1,0-1,1 2,0-2,2 3,0-3,1 4,0-4,2")]
        [TestCase(Both + "DROP x.index = 2 AND y.index BETWEEN 0 AND 1",
            "0,0-4,0 0,1-4,1 0,2-4,2 0,0-0,2 1,0-1,2 2,1-2,2 3,0-3,2 4,0-4,2")]
        [TestCase(Both + "DROP y.index = 1 AND x.index BETWEEN 2 AND 3",
            "0,0-4,0 0,1-2,1 3,1-4,1 0,2-4,2 0,0-0,2 1,0-1,2 2,0-2,2 3,0-3,2 4,0-4,2")]
        [TestCase(Both + "DROP 1 < x.index < 3 AND 0 < y.index < 1",
            "0,0-4,0 0,1-4,1 0,2-4,2 0,0-0,2 1,0-1,2 2,1-2,2 3,0-3,2 4,0-4,2")]
        // BETWEEN has the points at its ends, as in SQL, and so do the bars on them.
        [TestCase(Both + "DROP x.index BETWEEN 1 AND 3 AND y.index BETWEEN 0 AND 1",
            "0,0-4,0 0,1-1,1 3,1-4,1 0,2-4,2 0,0-0,2 1,1-1,2 2,1-2,2 3,1-3,2 4,0-4,2")]
        [TestCase(Both + "DROP 1 <= x.index < 3 AND 0 < y.index < 1",
            "0,0-4,0 0,1-4,1 0,2-4,2 0,0-0,2 1,1-1,2 2,1-2,2 3,0-3,2 4,0-4,2")]
        [TestCase(Both + "DROP x.index BETWEEN 2 AND 2",
            "0,0-4,0 0,1-4,1 0,2-4,2 0,0-0,2 1,0-1,2 3,0-3,2 4,0-4,2")]
        // Without a word about the other side, a range goes all the way there.
        [TestCase(Both + "DROP 1 < x.index < 3",
            "0,0-4,0 0,1-1,1 3,1-4,1 0,2-4,2 0,0-0,2 1,0-1,2 3,0-3,2 4,0-4,2")]
        // With nothing on its right side, a range goes on to the last point.
        [TestCase(Both + "DROP 1 < x.index", "0,0-4,0 0,1-1,1 0,2-4,2 0,0-0,2 1,0-1,2 4,0-4,2")]
        // The frame stays, and nothing is between points that do not exist.
        [TestCase(Both + "DROP x.index BETWEEN first AND last", "0,0-4,0 0,2-4,2 0,0-0,2 4,0-4,2")]
        [TestCase(Both + "DROP x.index BETWEEN 1 AND 9", All)]
        [TestCase(Both + "DROP x.index BETWEEN 3 AND 1", All)]
        // What another sentence makes is not dropped.
        [TestCase(Both + "DROP x.index BETWEEN first AND last DIVIDE m FROM x WHERE x.index = 2",
            "0,0-4,0 0,2-4,2 0,0-0,2 2,0-2,2 4,0-4,2")]
        public void BarsAreWhereTheTextSays(string sentences, string bars)
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(1f, 2f, 3f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 2f, 0f)).AddPoints(1f);
            using var structure = Create(sentences, _nothing, across, up);

            CheckBars(structure.Blueprint.Children.Single(), bars.Split(' '));
            foreach (var element in structure.Model.Elements) CheckSolid(element);
        }

        private const string Both = "DIVIDE m FROM h.points x, v.points y ";
        private const string All = "0,0-4,0 0,1-4,1 0,2-4,2 0,0-0,2 1,0-1,2 2,0-2,2 3,0-3,2 4,0-4,2";

        [TestCase("FILL pane FROM m", "0,0-4,2")]
        [TestCase(Both + "FILL pane FROM m",
            "0,0-1,1 1,0-2,1 2,0-3,1 3,0-4,1 0,1-1,2 1,1-2,2 2,1-3,2 3,1-4,2")]
        [TestCase(Both + "FILL pane AT x.index BETWEEN 1 AND 3 AND y.index BETWEEN 1 AND last FROM m EACH",
            "1,1-2,2 2,1-3,2")]
        [TestCase(Both + "FILL pane AT x.index BETWEEN 1 AND 3 FROM m WHOLE", "1,0-3,2")]
        [TestCase(Both + "FILL pane FROM m WHOLE FILL pane AT x.index BETWEEN 1 AND 2 FROM m WHOLE", "0,0-4,2 1,0-2,2")]
        [TestCase(Both + "FILL pane AT x.index BETWEEN 0 AND 2 AND x.index BETWEEN 1 AND 3 FROM m WHOLE", "1,0-2,2")]
        // Only whole cells are filled, but a part of a cell can be filled as a whole.
        [TestCase("DIVIDE m FROM v.points y FILL pane AT y.index BETWEEN 0 AND 1 FROM m", "0,0-4,1")]
        [TestCase("DIVIDE m FROM h.points x WHERE x.index % 2 = 0 FILL pane AT x.index BETWEEN 0 AND 3 FROM m",
            "0,0-2,2")]
        [TestCase("DIVIDE m FROM h.points x WHERE x.index % 2 = 0 FILL pane AT x.index BETWEEN 0 AND 1 FROM m", "")]
        [TestCase("DIVIDE m FROM h.points x WHERE x.index % 2 = 0 FILL pane AT x.index BETWEEN 0 AND 1 FROM m WHOLE",
            "0,0-1,2")]
        [TestCase(Both + "FILL pane AT x.index BETWEEN 2 AND 9 FROM m", "")]
        [TestCase(Both + "FILL pane AT x.index BETWEEN 2 AND 9 FROM m WHOLE", "")]
        // Cells become one where no bar stands between them.
        [TestCase(Both + "DROP 1 < x.index < 3 AND 0 < y.index < 1 FILL pane FROM m",
            "0,0-1,1 1,0-3,1 3,0-4,1 0,1-1,2 1,1-2,2 2,1-3,2 3,1-4,2")]
        // A bar with a free end does not divide a cell.
        [TestCase("DIVIDE m FROM h.points x DROP 1 < x.index < 4 DIVIDE m FROM v.points y "
            + "DROP x.index BETWEEN 0 AND 3 FILL pane FROM m", "0,0-1,2 1,0-4,2")]
        // Two lines cannot describe a cell that goes around a corner.
        [TestCase("DIVIDE m FROM h.points x WHERE x.index = 1 DIVIDE m FROM v.points y DROP x.index BETWEEN 0 AND 2 "
            + "DIVIDE m FROM x DROP x.index BETWEEN 1 AND 4 AND y.index BETWEEN 0 AND 1 FILL pane FROM m",
            "0,0-1,2 2,1-3,2 3,1-4,2")]
        public void FillsAreWhereTheTextSays(string sentences, string fills)
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(1f, 2f, 3f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 2f, 0f)).AddPoints(1f);
            using var structure = Create(sentences, _nothing, across, up);

            CheckFills(structure.Blueprint.Children.Single(), fills.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        // Changes --------------------
        [Test]
        public void BarsAndFillsFollowTheirPoints()
        {
            var nodes = new[] { new Node(), new Node(new Vector3(4f, 0f, 0f)), new Node(new Vector3(0f, 2f, 0f)) };
            using var across = CreateLine(nodes[0], nodes[1]).AddPoints(1f, 2f, 3f);
            using var up = CreateLine(nodes[0], nodes[2]).AddPoints(1f);
            using var structure = Create(
                Both + "DROP x.index = 1 AND y.index BETWEEN 1 AND last FILL pane FROM m",
                new PanelRule(0.02f), across, up);
            var lattice = structure.Blueprint.Children.Single();
            var (shapes, fills, elements) = (
                lattice.Shapes.ToArray(), lattice.Children.ToArray(), structure.Model.Elements.ToArray());
            var reports = 0;
            structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            // Everything stays the same object while only places change.
            nodes[0].Position = new Vector3(0f, -1f, 0.5f);
            ((ActualPoint)across.Points[2]).Location = new Location(2.5f);
            Assert.That(reports, Is.EqualTo(2));
            Assert.That(lattice.Shapes, Is.EqualTo(shapes));
            Assert.That(lattice.Children, Is.EqualTo(fills));
            Assert.That(structure.Model.Elements, Is.EqualTo(elements));
            CheckLikeRebuilt();

            // Another point changes the numbers of those behind it.
            reports = 0;
            var added = across.AddPoint(new Location(0.5f));
            Assert.That(reports, Is.EqualTo(1));
            Assert.That(lattice.Shapes.Count, Is.EqualTo(shapes.Length + 1));
            Assert.That(lattice.Shapes.Count(bar => bar.Line.Parent == up && bar.Line.Length < up.Length), Is.EqualTo(1));
            CheckLikeRebuilt();

            added.Dispose();
            CheckLikeRebuilt();

            // Nothing is left while one of the lines has no length.
            nodes[2].Position = nodes[0].Position;
            Assert.That((lattice.Shapes.Count, lattice.Children.Count), Is.EqualTo((0, 0)));
            Assert.That(structure.Model.Elements, Is.Empty);
            nodes[2].Position = new Vector3(0f, 2f, 0f);
            CheckLikeRebuilt();

            void CheckLikeRebuilt()
            {
                using var model = new Model();
                CheckLikeNew(structure, new Structure(
                    model, structure.Blueprint.Rule, ("horizontal", across), ("vertical", up)));
            }
        }

        [Test]
        public void FurtherBlueprintsGetTheirPartOfTheLines()
        {
            using var across = CreateLine(new Vector3(1f, 1f, 1f), new Vector3(5f, 1f, 1f)).AddPoints(1f, 2f, 3f);
            using var up = CreateLine(new Vector3(9f, 0f, 0f), new Vector3(9f, 2f, 0f)).AddPoints(1f);
            var found = new List<(Line Horizontal, Line Vertical)>();
            using var structure = Create(
                Both + "DROP 1 < x.index < 3 FILL pane AT x.index BETWEEN 1 AND 3 FROM m",
                new CodeRule(blueprint =>
                    found.Add((blueprint.GetBaseLine("horizontal"), blueprint.GetBaseLine("vertical")))),
                across, up);

            // The point of the line above is there, although no bar stands on it.
            var (horizontal, vertical) = found.Single();
            CheckNear(horizontal.Points[0].Position, new Vector3(2f, 1f, 1f));
            CheckNear(vertical.Points[0].Position, new Vector3(2f, 1f, 1f));
            Assert.That(GetDistances(horizontal), Is.EqualTo(new[] { 0f, 1f, 2f }).Within(1e-5f));
            Assert.That(GetDistances(vertical), Is.EqualTo(new[] { 0f, 1f, 2f }).Within(1e-5f));
            Assert.That(((FollowPoint)horizontal.Points[1]).Parent, Is.SameAs(across.Points[2]));
            Assert.That(horizontal.Points.Select(point => point.Origin),
                Is.EqualTo(new[] { PointOrigin.End, PointOrigin.Added, PointOrigin.End }));
            Assert.That(horizontal.Segment.Length, Is.EqualTo(2f).Within(1e-5f));
        }

        [Test]
        public void ATextCanFillAnother()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(2f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 2f, 0f));
            var inner = new SdlRule(@"
                DEFINE thin AS square(0.02)
                DEFINE pane AS blueprints['pane']
                SHAPE thin m FROM baselines['horizontal'], baselines['vertical']
                FILL pane FROM m",
                new Dictionary<string, Rule> { ["pane"] = new PanelRule(0.01f, 3) });
            using var structure = Create("DIVIDE m FROM h.points FILL pane FROM m", inner, across, up);

            // Panes three levels below are there at once, and come and go with their cells.
            Assert.That(CountPanes(), Is.EqualTo(2));
            var point = across.AddPoint(new Location(1f));
            Assert.That(CountPanes(), Is.EqualTo(3));
            point.Dispose();
            Assert.That(CountPanes(), Is.EqualTo(2));
            structure.Blueprint.Rule = _nothing;
            Assert.That(structure.Model.Elements, Is.Empty);

            int CountPanes() => GetAllBars(structure.Blueprint).Count(bar => bar.Material == 3);
        }

        [Test]
        public void CornersHaveBars()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(3f, 0f, 0f), new Vector3(3f, 0f, 3f)).AddPoints(5f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 2f, 0f));
            using var structure = Create("FILL pane FROM m", new PanelRule(0.02f), across, up);
            var lattice = structure.Blueprint.Children.Single();

            // The frame has a post on the corner, so there is one pane for each leg.
            Assert.That(lattice.Shapes.Count, Is.EqualTo(2 + 3));
            Assert.That(lattice.Children.Count, Is.EqualTo(2));
            foreach (var element in structure.Model.Elements) CheckSolid(element);
            var bounds = GetBounds(lattice.Children[1].Shapes.Single().Element);
            CheckNear(bounds.Min, new Vector3(2.99f, 0f, 0f));
            CheckNear(bounds.Max, new Vector3(3.01f, 2f, 3f));

            // One Blueprint for everything goes around the corner.
            structure.Blueprint.Rule = CreateRule("FILL pane FROM m WHOLE", new PanelRule(0.02f));
            var pane = structure.Blueprint.Children.Single().Children.Single().Shapes.Single().Element;
            CheckSolid(pane);
            Assert.That(GetVolume(pane), Is.EqualTo(6f * 2f * 0.02f).Within(1e-4f));
        }

        // Names --------------------
        [Test]
        public void NamesAreFoundWhenTheRuleIsUsed()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 2f, 0f));
            using var model = new Model();
            var single = new SdlRule("DEFINE s AS square(1)\nSHAPE s FROM baseline");
            var named = new SdlRule("DEFINE s AS square(1)\nSHAPE s FROM baselines['rail']");

            CheckMistake(2, () => new Structure(model, single, across, up));
            CheckMistake(2, () => new Structure(model, named, across));
            CheckMistake(2, () => new Structure(model, named, ("post", across), ("beam", up)));
            CheckMistake(5, () => new Structure(
                model, new SdlRule(Names + "FILL pane FROM m"), ("horizontal", across), ("vertical", up)));
            Assert.That(model.Elements, Is.Empty);

            // The only line is the same with and without its name.
            new Structure(model, single, ("rail", across));
            new Structure(model, named, ("post", up), ("rail", across));
            Assert.That(model.Elements.Count, Is.EqualTo(2));
        }

        [Test]
        public void RulesCannotFillThemselves()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 2f, 0f));
            using var model = new Model();
            var rules = new Dictionary<string, Rule>();
            rules["a"] = new SdlRule(Names.Replace("['pane']", "['b']") + "FILL pane FROM m", rules);
            rules["b"] = new SdlRule(Names.Replace("['pane']", "['c']") + "FILL pane FROM m", rules);
            rules["c"] = _nothing;
            Assert.DoesNotThrow(() => new Structure(model, rules["a"], ("horizontal", across), ("vertical", up)));

            rules["c"] = rules["b"];
            Throws("a");
            rules["c"] = rules["a"];
            Throws("a");
            Throws("b");

            void Throws(string name)
            {
                var exception = Assert.Throws<SdlException>(() =>
                    new Structure(model, rules[name], ("horizontal", across), ("vertical", up)));
                Assert.That(exception.Message, Does.Contain("fills itself"));
            }
        }

        // The lines of a further Blueprint are always the same, so nobody has to wait for a cell to find this.
        [TestCase("SHAPE beam FROM baseline"), TestCase("SHAPE beam FROM baselines['rail']")]
        public void FurtherBlueprintsOnlyGetTheirLines(string sentence)
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, Vector3.Zero);
            var exception = Assert.Throws<SdlException>(() =>
                Create("FILL pane FROM m", new SdlRule("DEFINE beam AS square(1)\n" + sentence), across, up));

            Assert.That((exception.Line, exception.Column), Is.EqualTo((5, 28)));
            Assert.That(exception.Message, Does.Contain("only gets 'horizontal' and 'vertical'"));
        }

        // A Rule in code can fail at any time, and another Rule still starts from the beginning after that.
        [Test]
        public void AFillThatFailsCanBeReplaced()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 2f, 0f));
            var fails = false;
            using var structure = Create(Both + "FILL pane FROM m", new CodeRule(_ =>
            {
                if (fails) throw new NotSupportedException();
            }), across, up);

            fails = true;
            Assert.Throws<NotSupportedException>(() => structure.Blueprint.Rule = structure.Blueprint.Rule);
            structure.Blueprint.Rule = CreateRule(Both + "FILL pane FROM m", new PanelRule(0.02f));
            across.AddPoints(1f);

            using var model = new Model();
            CheckLikeNew(structure, new Structure(
                model, structure.Blueprint.Rule, ("horizontal", across), ("vertical", up)));
        }

        // Fixture --------------------
        private static SdlRule CreateRule(string sentences, Rule pane) =>
            new(Names + sentences, new Dictionary<string, Rule> { ["pane"] = pane });

        private static Structure Create(string sentences, Rule pane, Line across, Line up) =>
            new(new Model(), CreateRule(sentences, pane), ("horizontal", across), ("vertical", up));

        private static void CheckMistake(int line, TestDelegate code) =>
            Assert.That(Assert.Throws<SdlException>(code).Line, Is.EqualTo(line));

        private static int CountRings(Shape bar, int corners)
        {
            var count = GetVertices(bar.Element).Length;
            Assert.That(count % corners, Is.Zero);
            return count / corners;
        }

        private static Prop GetProp(Structure structure, Point point) =>
            structure.Props.OrderBy(prop => Vector3.Distance(prop.Position, point.Position)).First();

        // Props are found by the way along the line, whatever lies beside it.
        private static void CheckProps(Structure structure, params (string Path, float Distance)[] expected)
        {
            var line = structure.Axes[0];
            Assert.That(
                structure.Props.Select(prop => (prop.ModelPath, GetDistance(prop))).OrderBy(each => each),
                Is.EqualTo(expected.OrderBy(each => each)));

            float GetDistance(Prop prop) => line.Points
                .OrderBy(point => Vector3.Distance(point.Position, prop.Position)).First().Distance;
        }

        private static void CheckTurn(Prop prop, Vector3 along, Vector3 up)
        {
            CheckNear(Vector3.Transform(Vector3.UnitZ, prop.Rotation), along);
            CheckNear(Vector3.Transform(Vector3.UnitY, prop.Rotation), up);
        }

        private static void CheckBars(Blueprint lattice, params string[] expected) =>
            Assert.That(lattice.Shapes.Select(bar => Describe(bar.Line)), Is.EquivalentTo(expected));

        private static Shape GetBar(Blueprint lattice, string way) =>
            lattice.Shapes.Single(bar => Describe(bar.Line) == way);

        private static string Describe(Line line)
        {
            var (from, to) = (line.Points[0].Position, line.Points[line.Points.Count - 1].Position);
            return $"{from.X:0.##},{from.Y:0.##}-{to.X:0.##},{to.Y:0.##}";
        }

        // Each fill from its lower left to its upper right corner.
        private static void CheckFills(Blueprint lattice, params string[] expected) =>
            Assert.That(lattice.Children.Select(child =>
            {
                var (across, up) = (child.GetBaseLine("horizontal"), child.GetBaseLine("vertical"));
                var from = across.Points[0].Position;
                CheckNear(up.Points[0].Position, from);

                return $"{from.X:0.##},{from.Y:0.##}-{from.X + across.Length:0.##},{from.Y + up.Length:0.##}";
            }), Is.EquivalentTo(expected));
    }
}
