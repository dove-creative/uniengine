using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using SegmentPin = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentPin;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Gdl")]
    public class GdlSplitTests
    {
        private const string Line =
            "DEFINE point p AS (0, 0) DEFINE point q AS (10, 0) DEFINE line a FROM p, q DEFINE point r ON a AT 4 ";


        // Lines --------------------
        [Test]
        public void TheLineStaysTheFrontPart()
        {
            var editor = CreateEditor(Line,
                "DEFINE point s AS (4, 5) DEFINE line up FROM r, s DEFINE line down FROM s, r DEFINE both AS r, s");
            var (line, attached, up, down) = (
                editor.GetLine("a"), editor.Get<SegmentPin>("r"), editor.GetLine("up"), editor.GetLine("down"));
            (line.TraversalOptions, line.CostPerUnit, line.Epsilon) = (TraversalOptions.Backward, 2.5f, 0.01f);
            editor.Run("SPLIT a AT r INTO a, b");
            var (point, back) = (editor.GetNode("r"), editor.GetLine("b"));

            Assert.That(editor.GetLine("a"), Is.SameAs(line));
            Assert.That((line.From, line.To, line.Length), Is.EqualTo((editor.GetNode("p"), point, 4f)));
            Assert.That((back.From, back.To, back.Length), Is.EqualTo((point, editor.GetNode("q"), 6f)));
            Assert.That(
                (back.TraversalOptions, back.CostPerUnit, back.Epsilon),
                Is.EqualTo((TraversalOptions.Backward, 2.5f, 0.01f)));

            // The point is an ordinary one now, and everything that ended at the attached one ends there.
            Assert.That((point.Position, up.From, down.To), Is.EqualTo((new Vector2(4, 0), point, point)));
            Assert.That((attached.IsIsolated, attached.IsDisposed), Is.EqualTo((true, false)));
            Assert.That(editor.Find("both"), Is.EqualTo(new[] { point, editor.GetNode("s") }));
            CheckConnections(editor);
            editor.Run("MOVE r TO (4, 1)");
            Assert.That(up.Length, Is.EqualTo(4f));
        }

        [Test]
        public void ThePartsGetTheirNames()
        {
            var editor = CreateEditor(Line, "SPLIT a AT r");
            Assert.That(editor.Sentences.Last(), Is.EqualTo("SPLIT a AT r INTO a, l1"));
            Assert.That(editor.GetLine("l1").To, Is.SameAs(editor.GetNode("q")));

            // Both names are new, and the old one still means the front.
            editor.Run("DEFINE point s ON l1 AT 2 SPLIT l1 AT s INTO x, y");
            Assert.That(editor.GetLine("x"), Is.SameAs(editor.GetLine("l1")));
            Assert.That(editor.GetLine("y").From, Is.SameAs(editor.GetNode("s")));

            // The same name twice means what it was given to last.
            editor.Run("DEFINE point t ON a AT 1 SPLIT a AT t INTO a, a");
            Assert.That(editor.GetLine("a").From, Is.SameAs(editor.GetNode("t")));
        }

        [Test]
        public void ALineWithoutANameGetsOne()
        {
            using var line = new Segment(new Node(), new Node(new Vector2(6, 0)));
            var editor = CreateEditor();
            editor.Selection = () => new object[] { line };
            editor.Run("DEFINE point r ON selected AT 2 SPLIT selected AT r");

            Assert.That(editor.Sentences, Is.EqualTo(new[]
            {
                "DEFINE l1 AS selected  -- (0, 0) to (6, 0)", "DEFINE point r ON l1 AT 2", "SPLIT l1 AT r INTO l1, l2",
            }));
        }

        // Lines that follow each other still do, whichever way the bundle goes along the line.
        [TestCase("a, b", "a a2 b")]
        [TestCase("b, a", "-b -a2 -a")]
        [TestCase("a, c", "a a2 -c")]
        [TestCase("c, a", "c -a2 -a")]
        [TestCase("b, c", "-b -c")]
        [TestCase("s, a, p", "s a a2 p")]
        // Another name of the line itself means its front part.
        [TestCase("a", "a")]
        public void ABundleKeepsBothParts(string bundle, string expected)
        {
            var editor = CreateEditor(Line,
                "DEFINE point s AS (10, 5) DEFINE line b FROM q, s DEFINE line c FROM p, q WITH quadratic((5, -9))",
                $"DEFINE g AS {bundle}");
            var isWay = editor.FindWay("g").Count > 0;
            editor.Run("SPLIT a AT r INTO a, a2");

            var backward = editor.FindWay("g").Where(view => !view.IsForward).Select(view => view.Source).ToArray();
            var names = new[] { "a", "a2", "b", "c", "p", "s" }.ToDictionary(name => editor.Find(name).Single());
            Assert.That(
                string.Join(" ", editor.Find("g").Select(each => (backward.Contains(each) ? "-" : "") + names[each])),
                Is.EqualTo(expected));
            Assert.That(editor.FindWay("g").Count > 0, Is.EqualTo(isWay));
        }

        [TestCase("AT 0")]
        [TestCase("AT 10")]
        [TestCase("AT 0 FROM last")]
        [TestCase("AT 0.000001")]
        public void AnEndIsNoPlaceToSplit(string place) =>
            CreateEditor(Line, $"DEFINE point x ON a {place}").Fail("SPLIT a AT ^x");

        // Every way to say where a point is stays as it was, and so does the place.
        [TestCase(LocationKind.Distance, true)]
        [TestCase(LocationKind.Distance, false)]
        [TestCase(LocationKind.Rate, true)]
        [TestCase(LocationKind.Rate, false)]
        public void OtherAttachedPointsKeepTheirPlaces(LocationKind kind, bool isForward)
        {
            foreach (var curve in new[] { "", " WITH quadratic((3, 12))", " WITH cubic((-4, 9), (14, 9))" })
            {
                var editor = CreateEditor(
                    $"DEFINE point p AS (0, 0) DEFINE point q AS (10, 0) DEFINE line a FROM p, q{curve}");
                var line = editor.GetLine("a");
                line.ShaperEntry?.Values.Add(ShaperValues.TargetSegmentLength, 0.1f);
                var distance = line.Length * 0.4f;
                editor.Run($"DEFINE point r ON a AT {Write(distance)}");

                var whole = kind == LocationKind.Rate ? 1f : line.Length;
                var pins = Enumerable.Range(0, 21).Select(i => (isForward ? i : 20 - i) / 20f)
                    .Select(rate => new SegmentPin(line, new Location(rate * whole, kind, isForward))).ToArray();
                var places = pins.Select(pin => pin.Position).ToArray();
                editor.Others = () => pins;
                editor.Run("SPLIT a AT r INTO a, b");

                for (int i = 0; i < pins.Length; i++)
                {
                    CheckNear(pins[i].Position, places[i], curve == "" ? 1e-5f : 2e-3f);
                    Assert.That((pins[i].Location.Kind, pins[i].Location.IsForward), Is.EqualTo((kind, isForward)));
                    Assert.That(pins[i].AnchorSegment, Is.SameAs(editor.GetLine(i <= 8 ? "a" : "b")), $"{i}");
                }
            }
        }

        // Curves --------------------
        // Both parts lie on the curve, and their ends and handles make the same curve as before.
        [Test]
        public void ACurveStaysTheSame()
        {
            var random = new Random(1);
            Vector2 Next() => new((float)random.NextDouble() * 40f - 20f, (float)random.NextDouble() * 40f - 20f);

            for (int i = 0; i < 300; i++)
            {
                var points = new[] { Next(), Next(), Next(), Next() }.Take(3 + i % 2).ToArray();
                var space = new PlanarGdlSpace();
                var name = points.Length == 3 ? "quadratic" : "cubic";
                var editor = CreateEditor(
                    $"DEFINE point p AS {space.Write(points[0])} DEFINE point q AS {space.Write(points[^1])}",
                    $"DEFINE line a FROM p, q WITH {name}({string.Join(", ", points[1..^1].Select(space.Write))})");
                var line = editor.GetLine("a");
                var rate = (float)random.NextDouble() * 0.98f + 0.01f;
                var (length, target) = (line.Length, 0.2f + i % 5);
                line.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = target;
                editor.Run($"DEFINE point r ON a AT {Write(line.Length * rate)}");
                var place = editor.Get<SegmentPin>("r").Position;
                editor.Run("SPLIT a AT r INTO a, b");

                // One parameter has to explain all of both parts. It shows best at the longer end of the polygon.
                var (front, back) = (GetPoints(line), GetPoints(editor.GetLine("b")));
                Assert.That((front[0], back[^1], front[^1]), Is.EqualTo((points[0], points[^1], back[0])));
                var isFirst = Vector2.Distance(points[0], points[1]) > Vector2.Distance(points[^2], points[^1]);
                var parameter = isFirst
                    ? GetRate(points[0], points[1], front[1])
                    : GetRate(points[^2], points[^1], back[^2]);
                for (var step = 0d; step <= 1d; step += 0.05d)
                {
                    CheckNear(Evaluate(front, step), Evaluate(points, parameter * step), 1e-4f);
                    CheckNear(Evaluate(back, step), Evaluate(points, parameter + (1d - parameter) * step), 1e-4f);
                }

                // The point goes from the straight piece to the curve beside it.
                CheckNear(front[^1], place, target / 2f);
                var entry = editor.GetLine("b").ShaperEntry;
                Assert.That(entry.Values[ShaperValues.TargetSegmentLength], Is.EqualTo(target));
                Assert.That(entry.Shaper, Is.SameAs(line.ShaperEntry.Shaper));
            }

            static double GetRate(Vector2 from, Vector2 to, Vector2 place) =>
                Vector2.Distance(from, place) / Vector2.Distance(from, to);
            static Vector2[] GetPoints(Segment line) => line.ShaperEntry.Handles.Select(handle => handle.Position)
                .Prepend(line.From.Position).Append(line.To.Position).ToArray();
        }

        private static Vector2 Evaluate(Vector2[] points, double rate)
        {
            var work = points.Select(point => (X: (double)point.X, Y: (double)point.Y)).ToArray();
            for (int count = work.Length - 1; count > 0; count--)
                for (int i = 0; i < count; i++)
                    work[i] = (Mix(work[i].X, work[i + 1].X), Mix(work[i].Y, work[i + 1].Y));

            return new Vector2((float)work[0].X, (float)work[0].Y);

            double Mix(double from, double to) => from + (to - from) * rate;
        }

        // A name of a handle means the handle of the front part, which has other ones now.
        [Test]
        public void HandlesOfOthersStayWhereTheyAre()
        {
            var editor = CreateEditor(
                "DEFINE point p AS (0, 0) DEFINE point q AS (10, 0) DEFINE line a FROM p, q WITH quadratic((5, 8)) "
                + "DEFINE h AS a.handles[0]");
            var shared = editor.GetLine("a").ShaperEntry.Handles[0];
            var entry = new QuadraticBezierShaper().CreateEntry();
            entry.Handles.Add(shared);
            using var other = new Segment(new Node(new Vector2(0, 5)), new Node(new Vector2(10, 5)), entry);
            var shape = other.Hinges.ToArray();
            editor.Run($"DEFINE point r ON a AT {Write(editor.GetLine("a").Length / 2f)} SPLIT a AT r INTO a, b");

            Assert.That(other.Hinges, Is.EqualTo(shape));
            Assert.That(editor.Find("h"), Is.EqualTo(editor.GetLine("a").ShaperEntry.Handles));
            CheckNear(editor.Get<ControlHandle<Vector2>>("h").Position, new Vector2(2.5f, 4f), 1e-2f);
            Assert.That(editor.Undo() && editor.Find("h").Single() == shared, Is.True);
        }

        [Test]
        public void OnlyBezierCurvesCanBeSplit()
        {
            var editor = CreateEditor(Line);
            using var line = new Segment(new Node(), new Node());
            var entry = new OffsetShaper(editor.GetLine("a")).CreateEntry();
            (entry.Values[OffsetShaper.From], entry.Values[OffsetShaper.To]) = (1f, 9f);
            (entry.Values[OffsetShaper.FromSide], entry.Values[OffsetShaper.ToSide]) = (2f, 2f);
            line.ShaperEntry = entry;
            Assert.That(line.Length, Is.EqualTo(8f).Within(1e-4f));

            editor.Selection = () => new object[] { line };
            editor.Fail("DEFINE x AS selected DEFINE point m ON x AT 1 SPLIT ^x AT m");
            Assert.That(line.ShaperEntry, Is.SameAs(entry));
        }
    }
}
