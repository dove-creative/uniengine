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
    [TestFixture, Category("LineCraft")]
    public class DslLinesTests
    {
        // Both texts are those of the document.
        private const string Window = @"
            DEFINE corner AS (0, 0, 0)

            LINE horizontal AS [corner, (7, 0, 0)]
            LINE vertical   AS [corner, (0, 3, 0)]

            SPLIT horizontal INTO 7                -- 6 points between 7 equal parts
            POINT ON vertical AT 0.5 FROM last     -- 0.5 below the top
        ";
        private const string Bars = @"
            DEFINE h    AS baselines['horizontal']
            DEFINE v    AS baselines['vertical']
            DEFINE beam AS square(0.1)

            SHAPE beam m FROM h, v
            DIVIDE m FROM h.points, v.points
        ";
        private const string Beam = "LINE beam AS [(0, 5, 3), (0, 5, 0), (6, 5, 0), (6, 5, 3)]";
        // What the mistakes need, in two lines.
        private const string Names =
            "DEFINE a AS (0, 0, 0) DEFINE b AS (1, 0, 0)\n"
            + "LINE h AS [a, b]\n";


        // Sentences --------------------
        [TestCase("")]
        [TestCase("-- only a comment")]
        [TestCase("DEFINE a AS (-.5, 0, -0)")]
        [TestCase("LINE\r\n    h AS [ -- a comment\r\n    (0, 0, 0),\r\n    (1, 0, 0)\r\n]")]
        [TestCase("DEFINE 모서리 AS (0, 0, 0) LINE 가로_1 AS [모서리, (1, 0, 0)] SPLIT 가로_1 INTO 1")]
        // Words that only mean something at their places can be names, too.
        [TestCase("DEFINE first AS (0, 0, 0) LINE last AS [first, (1, 0, 0)] POINT ON last AT 0 FROM last")]
        public void TextsWithoutMistakes(string text)
        {
            using var lines = new DslLines(text);
            Assert.That(lines.Text, Is.EqualTo(text));
        }

        // All of them are in line 3, behind the names.
        [TestCase(1, "line v AS [a, b]")]
        [TestCase(1, "LINES v AS [a, b]")]
        [TestCase(1, "SHAPE h FROM a")]
        [TestCase(1, "a")]
        [TestCase(8, "DEFINE a AS (1, 1, 1)")]
        [TestCase(8, "DEFINE h AS (1, 1, 1)")]
        [TestCase(8, "DEFINE baseline AS (1, 1, 1)")]
        [TestCase(10, "DEFINE c (1, 1, 1)")]
        [TestCase(13, "DEFINE c AS a")]
        [TestCase(13, "DEFINE c AS [a, b]")]
        [TestCase(18, "DEFINE c AS (1, 1)")]
        [TestCase(21, "DEFINE c AS (1, 1, 1, 1)")]
        [TestCase(14, "DEFINE c AS (a, 1, 1)")]
        [TestCase(6, "LINE a AS [a, b]")]
        [TestCase(6, "LINE h AS [a, b]")]
        [TestCase(6, "LINE baselines AS [a, b]")]
        [TestCase(8, "LINE v [a, b]")]
        [TestCase(11, "LINE v AS a, b")]
        [TestCase(12, "LINE v AS []")]
        [TestCase(11, "LINE v AS [a]")]
        [TestCase(14, "LINE v AS [a b]")]
        [TestCase(15, "LINE v AS [a, ]")]
        [TestCase(15, "LINE v AS [a, c]")]
        [TestCase(15, "LINE v AS [a, h]")]
        [TestCase(12, "LINE v AS [v, b]")]
        [TestCase(15, "LINE v AS [a, a, b]")]
        [TestCase(15, "LINE v AS [a, (0, 0, 0), b]")]
        [TestCase(18, "LINE v AS [a, b, (1, 0, 0.00005)]")]
        [TestCase(16, "LINE v AS [a, b")]
        [TestCase(7, "SPLIT a INTO 2")]
        [TestCase(7, "SPLIT v INTO 2")]
        [TestCase(9, "SPLIT h IN 2")]
        [TestCase(14, "SPLIT h INTO 0")]
        [TestCase(14, "SPLIT h INTO -2")]
        [TestCase(14, "SPLIT h INTO 2.5")]
        [TestCase(7, "POINT h AT 1")]
        [TestCase(10, "POINT ON a AT 1")]
        [TestCase(12, "POINT ON h 1")]
        [TestCase(15, "POINT ON h AT -1")]
        [TestCase(15, "POINT ON h AT last")]
        [TestCase(22, "POINT ON h AT 1 FROM first")]
        [TestCase(21, "POINT ON h AT 1 FROM")]
        public void MistakesAreFound(int column, string text)
        {
            var exception = Assert.Throws<DslException>(() => new DslLines(Names + text));

            Assert.That((exception.Line, exception.Column), Is.EqualTo((3, column)), exception.Message);
        }

        [Test]
        public void TheWordsOfLinesAreNotForRules()
        {
            foreach (var text in new[] { "LINE h AS [(0, 0, 0), (1, 0, 0)]", "SPLIT h INTO 2", "POINT ON h AT 1" })
                Assert.That(Assert.Throws<DslException>(() => new DslRule(text)).Column, Is.EqualTo(1));
        }

        [Test]
        public void ATextIsNeeded() => Assert.Throws<ArgumentNullException>(() => new DslLines(null));

        // Lines --------------------
        [Test]
        public void StraightLinesGetTheirPoints()
        {
            using var lines = new DslLines(Window);
            var (across, up) = (lines["horizontal"], lines["vertical"]);

            Assert.That(lines.Select(each => each.Name), Is.EqualTo(new[] { "horizontal", "vertical" }));
            Assert.That(lines.Select(each => each.Line), Is.EqualTo(new[] { across, up }));
            Assert.That((lines.Count, lines[1].Line), Is.EqualTo((2, up)));
            Assert.That(GetDistances(across), Is.EqualTo(new[] { 0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f }).Within(1e-5f));
            Assert.That(GetDistances(up), Is.EqualTo(new[] { 0f, 2.5f, 3f }).Within(1e-5f));
            CheckNear(up.Points[2].Position, new Vector3(0f, 3f, 0f));
            Assert.That(
                lines.Nodes.Select(node => node.Position),
                Is.EqualTo(new[] { Vector3.Zero, new Vector3(7f, 0f, 0f), new Vector3(0f, 3f, 0f) }));
        }

        // The added points are Points like any others: equal parts stay equal, and distances stay as they are.
        [Test]
        public void PointsFollowTheLine()
        {
            using var lines = new DslLines(Window + "POINT ON horizontal AT 8  POINT ON vertical AT 1");
            Assert.That(lines["horizontal"].Points.Count, Is.EqualTo(8));

            lines.Nodes[1].Position = new Vector3(14f, 0f, 0f);
            lines.Nodes[2].Position = new Vector3(0f, 4f, 0f);
            // The point at 8 is on the line now, at the place of one of the equal parts.
            Assert.That(
                GetDistances(lines["horizontal"]),
                Is.EqualTo(new[] { 0f, 2f, 4f, 6f, 8f, 10f, 12f, 14f }).Within(1e-5f));
            Assert.That(GetDistances(lines["vertical"]), Is.EqualTo(new[] { 0f, 1f, 3.5f, 4f }).Within(1e-5f));
        }

        [Test]
        public void ALineTurnsAtItsPlaces()
        {
            using var lines = new DslLines(Beam + " POINT ON beam AT 4");
            var line = lines["beam"];

            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 3f, 4f, 9f, 12f }).Within(1e-5f));
            Assert.That(
                line.Points.Select(point => point.IsCorner), Is.EqualTo(new[] { false, true, false, true, false }));
            CheckNear(line.Points[2].Position, new Vector3(1f, 5f, 0f));
        }

        // The line goes straight through this place, so nothing is there until it turns.
        [Test]
        public void APlaceOnTheWayIsNoPoint()
        {
            using var lines = new DslLines("LINE h AS [(0, 0, 0), (1, 0, 0), (3, 0, 0)]");
            Assert.That(GetDistances(lines["h"]), Is.EqualTo(new[] { 0f, 3f }));

            lines.Nodes[1].Position = new Vector3(0f, 1f, 0f);
            Assert.That(lines["h"].Points.Count, Is.EqualTo(3));
        }

        [Test]
        public void ALineCanComeBackToItsStart()
        {
            using var lines = new DslLines("DEFINE a AS (0, 0, 0) LINE h AS [a, (2, 0, 0), (2, 1, 0), a]");

            Assert.That(lines.Nodes.Count, Is.EqualTo(3));
            Assert.That(lines["h"].Points.Count, Is.EqualTo(4));
            lines.Nodes[0].Position = new Vector3(0f, 1f, 0f);
            Assert.That(lines["h"].Length, Is.EqualTo(MathF.Sqrt(5f) + 1f + 2f).Within(1e-5f));
        }

        // Nodes --------------------
        [Test]
        public void OnlyANameMakesLinesShareANode()
        {
            using var lines = new DslLines(@"
                DEFINE a AS (0, 0, 0)
                DEFINE unused AS (5, 5, 5)
                LINE x AS [a, (1, 0, 0)]
                LINE y AS [a, (0, 1, 0), (1, 1, 0)]
                LINE z AS [(0, 0, 0), (0, 0, 1)]");
            Assert.That(lines.Nodes.Count, Is.EqualTo(6));

            lines.Nodes[0].Position = new Vector3(0f, 0f, 2f);
            CheckNear(lines["x"].Points[0].Position, new Vector3(0f, 0f, 2f));
            CheckNear(lines["y"].Points[0].Position, new Vector3(0f, 0f, 2f));
            CheckNear(lines["z"].Points[0].Position, Vector3.Zero);
        }

        // Structures --------------------
        [Test]
        public void ARuleFindsTheLinesByTheirNames()
        {
            using var lines = new DslLines(Window);
            using var structure = new Structure(new Model(), new DslRule(Bars), lines);
            Assert.That(structure.Axes, Is.EqualTo(new[] { lines["horizontal"], lines["vertical"] }));
            Assert.That(GetAllBars(structure.Blueprint).Length, Is.EqualTo(8 + 3));
            CheckLikeCode(new Vector3(7f, 0f, 0f), new Vector3(0f, 3f, 0f));

            lines.Nodes[1].Position = new Vector3(9f, 0f, 0f);
            lines.Nodes[2].Position = new Vector3(0f, 2f, 0f);
            CheckLikeCode(new Vector3(9f, 0f, 0f), new Vector3(0f, 2f, 0f));

            void CheckLikeCode(Vector3 right, Vector3 top)
            {
                var across = CreateLine(Vector3.Zero, right);
                var up = CreateLine(Vector3.Zero, top);
                across.Divide(7);
                up.AddPoint(new Location(0.5f, isForward: false));
                using var expected = new Structure(
                    new Model(), new DslRule(Bars), ("horizontal", across), ("vertical", up));
                CheckLikeNew(structure, expected);
            }
        }

        [Test]
        public void ATurningLineMakesTheSameBeamAsCode()
        {
            var rule = new DslRule("DEFINE s AS square(0.2) SHAPE s FROM baseline");
            using var lines = new DslLines(Beam);
            using var structure = new Structure(new Model(), rule, lines);
            using var line = CreateLine(
                new Vector3(0f, 5f, 3f), new Vector3(0f, 5f, 0f), new Vector3(6f, 5f, 0f), new Vector3(6f, 5f, 3f));
            using var expected = new Structure(new Model(), rule, line);

            CheckLikeNew(structure, expected);
        }

        [Test]
        public void AStructureTakesNamedLinesAtOnce()
        {
            var rule = new DslRule("DEFINE s AS square(0.2) SHAPE s FROM baselines['b']");
            var axes = new List<(string, Line)>
            {
                ("a", CreateLine(Vector3.Zero, Vector3.UnitX)),
                ("b", CreateLine(Vector3.Zero, Vector3.UnitY)),
            };
            using var structure = new Structure(new Model(), rule, axes);
            Assert.That(GetAllBars(structure.Blueprint).Single().Line, Is.SameAs(axes[1].Item2));

            axes[1] = ("a", axes[1].Item2);
            Assert.Throws<ArgumentException>(() => new Structure(new Model(), rule, axes));
            Assert.Throws<ArgumentException>(() => new Structure(new Model(), rule, new DslLines("")));
            Assert.Throws<ArgumentNullException>(() => new Structure(new Model(), rule, (DslLines)null));
        }

        // Lifetime --------------------
        [Test]
        public void EverythingEndsTogether()
        {
            var model = new Model();
            var lines = new DslLines(Window + Beam);
            var structure = new Structure(model, new DslRule(Bars), lines);
            var segments = lines.Select(each => each.Line.Segment).ToArray();
            var legs = lines.Nodes.SelectMany(node => node.Segments).Distinct().ToArray();
            Assert.That(legs.Length, Is.EqualTo(5));

            lines.Dispose();
            Assert.That(lines.IsDisposed && structure.IsDisposed && !model.IsDisposed);
            Assert.That(model.Elements, Is.Empty);
            Assert.That(lines.All(each => each.Line.IsDisposed));
            Assert.That(segments.All(segment => segment.IsDisposed) && legs.All(leg => leg.IsDisposed));
            Assert.That(lines.Nodes.All(node => node.IsDisposed));
            Assert.DoesNotThrow(lines.Dispose);
        }

        [Test]
        public void PartsCanEndBefore()
        {
            var lines = new DslLines(Window + Beam);
            lines["vertical"].Dispose();
            lines.Nodes[1].Dispose();
            Assert.That(
                lines.Select(each => each.Line.Points.Count), Is.EqualTo(new[] { 0, 0, 4 }));

            Assert.DoesNotThrow(lines.Dispose);
            Assert.That(lines.Nodes.All(node => node.IsDisposed));
        }

        [Test]
        public void UnknownNamesAreNotFound()
        {
            using var lines = new DslLines(Window);
            Assert.Throws<ArgumentException>(() => _ = lines["corner"]);
            Assert.Throws<ArgumentException>(() => _ = lines[null]);
        }
    }
}
