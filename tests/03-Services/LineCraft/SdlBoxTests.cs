using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    // What a text makes of three lines. The box goes from 0,0,0 to 3,2,2, with a point at every whole number.
    [TestFixture, Category("LineCraft")]
    public class SdlBoxTests
    {
        // The example of the document.
        private const string Example = @"
            DEFINE a     AS baselines['width']
            DEFINE b     AS baselines['height']
            DEFINE c     AS baselines['depth']
            DEFINE beam  AS square(0.1)
            DEFINE glass AS blueprints['glass']

            SHAPE beam m FROM a, b, c
            DIVIDE m
                FROM a.points x, b.points y, c.points z
                DROP z.index = first AND x.index % 2 != 0 AND y.index BETWEEN 1 AND last    -- only on the front

            FILL glass AT y.index BETWEEN first AND last FROM m    -- the four walls
        ";
        // What the other boxes start with.
        private const string Names = @"
            DEFINE a AS baselines['a'] DEFINE b AS baselines['b'] DEFINE c AS baselines['c']
            DEFINE beam AS square(0.1) DEFINE pane AS blueprints['pane']
            SHAPE beam m FROM a, b, c
        ";
        private const string All = "DIVIDE m FROM a.points x, b.points y, c.points z ";
        private static readonly Rule _nothing = new CodeRule(_ => { });

        private Node[] _nodes;
        private Line[] _lines;


        // Fixture --------------------
        [SetUp]
        public void SetUp()
        {
            _nodes = new[]
            {
                new Node(), new Node(new Vector3(3f, 0f, 0f)), new Node(new Vector3(0f, 2f, 0f)),
                new Node(new Vector3(0f, 0f, 2f)),
            };
            _lines = _nodes.Skip(1).Select(node => CreateLine(_nodes[0], node)).ToArray();
            _lines[0].AddPoints(1f, 2f);
            _lines[1].AddPoints(1f);
            _lines[2].AddPoints(1f);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var line in _lines) line.Dispose();
        }

        private Structure Create(string sentences, Rule pane = null) => new(
            new Model(), CreateRule(sentences, pane), ("a", _lines[0]), ("b", _lines[1]), ("c", _lines[2]));

        private static SdlRule CreateRule(string sentences, Rule pane = null) =>
            new(Names + sentences, new Dictionary<string, Rule> { ["pane"] = pane ?? _nothing });

        private static Blueprint GetLattice(Structure structure) => structure.Blueprint.Children.Single();

        private static string[] GetWays(Structure structure) =>
            GetAllBars(structure.Blueprint).Select(bar => Describe(bar.Line)).ToArray();

        private static string Describe(Line line) =>
            $"{Describe(line.Points[0].Position)}-{Describe(line.Points[line.Points.Count - 1].Position)}";

        private static string Describe(Vector3 position) => $"{position.X:0.##},{position.Y:0.##},{position.Z:0.##}";

        // Each fill from the start of its lines to the opposite corner.
        private static string[] GetFills(Structure structure) => GetLattice(structure).Children.Select(child =>
        {
            var (across, up) = (child.GetBaseLine("horizontal"), child.GetBaseLine("vertical"));
            var from = across.Points[0].Position;
            CheckNear(up.Points[0].Position, from);
            var to = across.Points[across.Points.Count - 1].Position + up.Points[up.Points.Count - 1].Position - from;

            return $"{Describe(from)}-{Describe(to)}";
        }).ToArray();

        // What the text leaves out or adds, compared with another one.
        private void CheckDifference(string sentences, string others, string missing, string added = "")
        {
            using var structure = Create(sentences);
            using var other = Create(others);
            var (ways, otherWays) = (GetWays(structure), GetWays(other));

            Assert.That(ways, Is.Unique);
            Assert.That(otherWays.Except(ways), Is.EquivalentTo(Split(missing)));
            Assert.That(ways.Except(otherWays), Is.EquivalentTo(Split(added)));
            foreach (var element in structure.Model.Elements) CheckSolid(element);
        }

        private static string[] Split(string ways) => ways.Split(' ', StringSplitOptions.RemoveEmptyEntries);


        // Example --------------------
        [Test]
        public void ABoxHasARingAtEachPointAndPanesOnItsWalls()
        {
            var rule = new SdlRule(Example, new Dictionary<string, Rule> { ["glass"] = new PanelRule(0.02f, 1) });
            using var structure = new Structure(
                new Model(), rule, ("width", _lines[0]), ("height", _lines[1]), ("depth", _lines[2]));

            // 12 edges and 4 rings, where one post is only shorter. Its two cells become one.
            var bars = GetLattice(structure).Shapes.Select(bar => Describe(bar.Line)).ToArray();
            Assert.That(bars.Length, Is.EqualTo(12 + 4 * 4));
            Assert.That(bars, Does.Contain("1,0,0-1,1,0").And.Contain("2,0,0-2,2,0").And.Contain("1,0,2-1,2,2"));
            Assert.That(bars, Does.Not.Contain("1,0,0-1,2,0"));
            Assert.That(GetFills(structure).Length, Is.EqualTo(5 + 6 + 4 + 4));
            Assert.That(GetFills(structure), Does.Contain("0,1,0-2,2,0").And.Contain("0,1,2-1,2,2"));
            foreach (var element in structure.Model.Elements) CheckSolid(element);
        }

        // Bars --------------------
        [Test]
        public void ThreeLinesMakeTheEdgesOfABox()
        {
            foreach (var point in _lines.SelectMany(line => line.Points.OfType<ActualPoint>()).ToArray())
                if (point.Origin == PointOrigin.Added) point.Dispose();
            using var structure = Create("");
            var thin = new BeamRule(Section.Rectangle(0.1f, 0.1f));
            using var grid = new Structure(new Model(), new GridRule(thin, thin, thin), _lines[0], _lines[1], _lines[2]);

            Assert.That(GetWays(structure).Length, Is.EqualTo(12));
            Assert.That(GetWays(structure), Is.Unique);
            Assert.That(GetWays(structure), Is.EquivalentTo(GetWays(grid)));
            CheckLikeNew(structure, grid);
        }

        [Test]
        public void PointsOnlyMatterWhenTheyDivide()
        {
            using var structure = Create("");
            Assert.That(GetWays(structure).Length, Is.EqualTo(12));
        }

        [Test]
        public void APointPutsARingAroundTheBox() => CheckDifference(
            "DIVIDE m FROM a.points x WHERE x.index = 2", "", "",
            "2,0,0-2,2,0 2,0,2-2,2,2 2,0,0-2,0,2 2,2,0-2,2,2");

        // The bars of a grid are the same, with those inside of the box.
        [Test]
        public void NoBarGoesThroughTheBox()
        {
            using var structure = Create(All);
            var thin = new BeamRule(Section.Rectangle(0.1f, 0.1f));
            using var grid = new Structure(new Model(), new GridRule(thin, thin, thin), _lines[0], _lines[1], _lines[2]);

            var inside = new[] { "0,1,1-3,1,1", "1,0,1-1,2,1", "2,0,1-2,2,1", "1,1,0-1,1,2", "2,1,0-2,1,2" };
            Assert.That(GetWays(structure), Is.Unique);
            Assert.That(GetWays(structure), Is.EquivalentTo(GetWays(grid).Except(inside)));
            foreach (var element in structure.Model.Elements) CheckSolid(element);
        }

        [Test]
        public void ACommaIsLikeAnotherSentence() => CheckDifference(
            All, "DIVIDE m FROM c.points DIVIDE m FROM a.points DIVIDE m FROM b.points", "");

        // The first condition chooses the face, as it is agreed for DROP and FILL.
        [TestCase("z.index = first AND x.index % 2 != 0 AND y.index BETWEEN 1 AND last", "1,0,0-1,2,0", "1,0,0-1,1,0")]
        [TestCase("z.index = last AND x.index % 2 != 0 AND y.index BETWEEN 1 AND last", "1,0,2-1,2,2", "1,0,2-1,1,2")]
        [TestCase("z.index = 0 AND x.index BETWEEN first AND last", "1,0,0-1,2,0 2,0,0-2,2,0 0,1,0-3,1,0", "")]
        [TestCase("x.index = last AND 0 < y.index < 1", "3,0,1-3,2,1", "3,1,1-3,2,1")]
        [TestCase("y.index = last AND 1 < x.index < 2", "0,2,1-3,2,1", "0,2,1-1,2,1 2,2,1-3,2,1")]
        // The bar on the point at the end of BETWEEN goes, too.
        [TestCase("x.index = last AND y.index BETWEEN 0 AND 1", "3,0,1-3,2,1 3,1,0-3,1,2", "3,1,1-3,2,1")]
        // Without a face, it is about all faces that have both. The last point of a has an odd number, but that is no word
        // about the face there.
        [TestCase("x.index % 2 != 0 AND y.index BETWEEN 1 AND last",
            "1,0,0-1,2,0 1,0,2-1,2,2", "1,0,0-1,1,0 1,0,2-1,1,2")]
        // A range clears all faces that its line is on, and not those at its ends.
        [TestCase("z.index BETWEEN first AND last",
            "0,0,1-0,2,1 3,0,1-3,2,1 0,0,1-3,0,1 0,2,1-3,2,1 0,1,0-0,1,2 3,1,0-3,1,2 "
            + "1,0,0-1,0,2 2,0,0-2,0,2 1,2,0-1,2,2 2,2,0-2,2,2", "")]
        // Nothing has this number, and a face is only chosen by its end.
        [TestCase("z.index = 2 AND x.index BETWEEN first AND last", "", "")]
        [TestCase("z.index = 9 AND x.index BETWEEN first AND last", "", "")]
        [TestCase("z IS stop AND x.index BETWEEN first AND last", "", "")]
        [TestCase("x.index % 3 = 0 AND y.index BETWEEN first AND last", "", "")]
        public void BarsCanBeDroppedOnAFace(string condition, string missing, string added) =>
            CheckDifference(All + "DROP " + condition, All, missing, added);

        // The section is 0.4 high along the third line, and 0.1 along the first one.
        [TestCase("", 2.4f)]
        [TestCase("DROP q.index = last AND p.index BETWEEN first AND last", 2.1f)]
        public void ABarEndsOnThoseThatAreThere(string drop, float top)
        {
            using var structure = Create(@"
                DEFINE deep AS [(-0.2, -0.1), (0.4, -0.1), (0.4, 0.1), (-0.2, 0.1), (-0.2, -0.1)]
                SHAPE deep n FROM a, b, c
                DIVIDE n FROM a.points p, b.points q " + drop);
            var bars = structure.Blueprint.Children[1].Shapes;

            Assert.That(GetTop("1,0,0-1,2,0"), Is.EqualTo(top).Within(1e-5f));
            Assert.That(GetTop("0,0,0-0,2,0"), Is.EqualTo(2.4f).Within(1e-5f));
            foreach (var element in structure.Model.Elements) CheckSolid(element);

            float GetTop(string way) => GetBounds(bars.Single(bar => Describe(bar.Line) == way).Element).Max.Y;
        }

        // Fills --------------------
        [Test]
        public void EveryFaceIsFilled()
        {
            using var structure = Create("FILL pane FROM m", new PanelRule(0.02f, 1));
            Assert.That(GetFills(structure), Is.EquivalentTo(Split(
                "0,0,0-3,2,0 0,0,2-3,2,2 0,0,0-0,2,2 3,0,0-3,2,2 0,0,0-3,0,2 0,2,0-3,2,2")));

            var panes = GetAllBars(structure.Blueprint).Where(bar => bar.Material == 1).ToArray();
            foreach (var pane in panes) CheckSolid(pane.Element);
            Assert.That(panes.Sum(pane => GetVolume(pane.Element)),
                Is.EqualTo(2f * (3f * 2f + 3f * 2f + 2f * 2f) * 0.02f).Within(1e-4f));
        }

        // The second line goes upward on all walls, so that the same Rule fits each of them.
        [Test]
        public void FillsStandUprightOnTheWalls()
        {
            using var structure = Create("FILL pane FROM m WHOLE");

            Assert.That(
                GetLattice(structure).Children.Select(child => string.Concat(child.BaseLines.Select(GetName))),
                Is.EquivalentTo(new[] { "ab", "ab", "cb", "cb", "ac", "ac" }));

            char GetName(Line line) => "abc"[Array.IndexOf(_lines, line.Parent)];
        }

        [TestCase("AT z.index = first FROM m WHOLE", "0,0,0-3,2,0")]
        [TestCase("AT z.index = last FROM m WHOLE", "0,0,2-3,2,2")]
        [TestCase("AT z.index = first FROM m",
            "0,0,0-1,1,0 1,0,0-2,1,0 2,0,0-3,1,0 0,1,0-1,2,0 1,1,0-2,2,0 2,1,0-3,2,0")]
        [TestCase("AT z.index = 0 AND y.index BETWEEN 1 AND last AND x.index BETWEEN 0 AND 2 FROM m",
            "0,1,0-1,2,0 1,1,0-2,2,0")]
        [TestCase("AT y.index = last FROM m WHOLE", "0,2,0-3,2,2")]
        [TestCase("AT x.index = last AND y.index BETWEEN 0 AND 1 FROM m", "3,0,0-3,1,1 3,0,1-3,1,2")]
        // A range is on the walls, but not on the floor and the ceiling.
        [TestCase("AT y.index BETWEEN first AND last FROM m WHOLE", "0,0,0-3,2,0 0,0,2-3,2,2 0,0,0-0,2,2 3,0,0-3,2,2")]
        [TestCase("AT y.index BETWEEN first AND 1 FROM m WHOLE", "0,0,0-3,1,0 0,0,2-3,1,2 0,0,0-0,1,2 3,0,0-3,1,2")]
        [TestCase("AT y.index BETWEEN 1 AND 2 AND x.index BETWEEN 1 AND 2 FROM m", "1,1,0-2,2,0 1,1,2-2,2,2")]
        [TestCase("AT x.index BETWEEN 0 AND 1 AND y.index BETWEEN 0 AND 1 AND z.index BETWEEN 0 AND 1 FROM m", "")]
        public void FillsAreOnTheirFaces(string sentence, string fills)
        {
            using var structure = Create(All + "FILL pane " + sentence);
            Assert.That(GetFills(structure), Is.EquivalentTo(Split(fills)));
        }

        // The example that was agreed on, with the cells that become one.
        [Test]
        public void CellsAreThoseOfTheirFace()
        {
            using var structure = Create(All + @"
                DROP z.index = first AND x.index % 2 != 0 AND y.index BETWEEN 1 AND last
                FILL pane AT z.index = first AND y.index BETWEEN 1 AND last FROM m
                FILL pane AT z.index = last AND y.index BETWEEN 1 AND last FROM m");

            Assert.That(GetFills(structure), Is.EquivalentTo(Split(
                "0,1,0-2,2,0 2,1,0-3,2,0 0,1,2-1,2,2 1,1,2-2,2,2 2,1,2-3,2,2")));
        }

        [Test]
        public void ATextForAWindowFillsEveryWall()
        {
            var window = new SdlRule(@"
                DEFINE h AS baselines['horizontal'] DEFINE v AS baselines['vertical'] DEFINE thin AS square(0.02)
                SHAPE thin m FROM h, v
                DIVIDE m FROM v.points");
            using var structure = Create("FILL pane FROM m WHOLE", window);

            // The point half way up comes along to each wall, and that of the third line to the floor and the ceiling.
            var bars = GetLattice(structure).Children.Select(child => GetAllBars(child).Length);
            Assert.That(bars, Is.EqualTo(Enumerable.Repeat(5, 6)));
        }

        // Changes --------------------
        [Test]
        public void ABoxFollowsItsLines()
        {
            using var structure = Create(All + @"
                DROP z.index = first AND x.index = 1 AND y.index BETWEEN 1 AND last
                FILL pane FROM m FILL pane AT y.index = last FROM m WHOLE", new PanelRule(0.02f, 1));
            var lattice = GetLattice(structure);
            var (shapes, fills, elements) = (
                lattice.Shapes.ToArray(), lattice.Children.ToArray(), structure.Model.Elements.ToArray());
            var reports = 0;
            structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            // Everything stays the same object while only places change.
            _nodes[0].Position = new Vector3(0.2f, -1f, 0.5f);
            _nodes[3].Position = new Vector3(0f, 0.5f, 4f);
            Assert.That(reports, Is.EqualTo(2));
            Assert.That(lattice.Shapes, Is.EqualTo(shapes));
            Assert.That(lattice.Children, Is.EqualTo(fills));
            Assert.That(structure.Model.Elements, Is.EqualTo(elements));
            CheckLikeRebuilt();

            reports = 0;
            var added = _lines[2].AddPoint(new Location(0.5f));
            Assert.That(reports, Is.EqualTo(1));
            Assert.That(lattice.Shapes.Count, Is.EqualTo(shapes.Length + 4));
            CheckLikeRebuilt();
            added.Dispose();
            CheckLikeRebuilt();

            // Nothing is left while one of the lines has no length.
            _nodes[3].Position = _nodes[0].Position;
            Assert.That((lattice.Shapes.Count, lattice.Children.Count), Is.EqualTo((0, 0)));
            Assert.That(structure.Model.Elements, Is.Empty);
            _nodes[3].Position = new Vector3(0f, 0f, 2f);
            CheckLikeRebuilt();

            void CheckLikeRebuilt()
            {
                using var model = new Model();
                CheckLikeNew(structure, new Structure(
                    model, structure.Blueprint.Rule, ("a", _lines[0]), ("b", _lines[1]), ("c", _lines[2])));
            }
        }

        [Test]
        public void CornersHaveBarsOnTheEdges()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(3f, 0f, 0f), new Vector3(3f, 0f, -3f));
            using var structure = new Structure(
                new Model(),
                CreateRule(
                    "DIVIDE m FROM b.points y WHERE y IS stop FILL pane AT y.index BETWEEN first AND last FROM m WHOLE",
                    new PanelRule(0.02f)),
                ("a", across), ("b", _lines[1]), ("c", _lines[2]));

            // The corner gives a ring, like an end. The long bars go around it.
            Assert.That(GetLattice(structure).Shapes.Count, Is.EqualTo(4 + 3 * 4));
            Assert.That(GetLattice(structure).Children.Count, Is.EqualTo(4));
            foreach (var element in structure.Model.Elements) CheckSolid(element);
        }
    }
}
