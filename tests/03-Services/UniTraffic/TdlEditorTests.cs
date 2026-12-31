using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TdlFixture;
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class TdlEditorTests
    {
        // Templates --------------------
        [TestCase("(-1.5b, 1.5f) WIDTH 3 SHOULDER 1", "(-1.5b, 1.5f) WIDTH 3 SHOULDER 1")]
        [TestCase("(1.5) WIDTH 3 SHOULDER 0", "(1.5f) WIDTH 3", TestName = "ForwardWithoutAShoulder")]
        [TestCase("(-1.5 b, 1.75 f)\nWIDTH 3, 3.5", "(-1.5b, 1.75f) WIDTH 3, 3.5", TestName = "OneWidthForEachLane")]
        [TestCase("(-1.5b, 1.5f) WIDTH 3, 3", "(-1.5b, 1.5f) WIDTH 3", TestName = "OneWidthForAll")]
        public void ATemplateIsWrittenAsItIsRead(string text, string expected)
        {
            using var editor = new TdlEditor();
            editor.Run($"DEFINE template t AS {text}");

            Assert.That(editor.Sentences, Is.EqualTo(new[] { $"DEFINE template t AS {expected}" }));
            Assert.That(editor.FindTemplate("t").Lanes.Count, Is.EqualTo(expected.Contains(",") ? 2 : 1));
            Assert.That((editor.Roads.Count, editor.FindTemplate("other")), Is.EqualTo((0, (Template)null)));
        }

        [Test]
        public void ATemplateHasTheLanesOfItsText()
        {
            using var editor = new TdlEditor();
            editor.Run("DEFINE template t AS (-4b, 1.75f, 5.25b) WIDTH 2.5, 3.5, 3.5 SHOULDER 0.7");
            var template = editor.FindTemplate("t");

            Assert.That(template.Shoulder, Is.EqualTo(0.7f));
            Assert.That(template.Lanes, Is.EqualTo(new[]
            {
                new LaneData(-4f, B, 2.5f), new LaneData(1.75f, F, 3.5f), new LaneData(5.25f, B, 3.5f),
            }));
        }

        // The place is the one of the first word that is wrong.
        [TestCase("DEFINE template t AS (-1.5b, 1.5f)", 1, 35, "WIDTH")]
        [TestCase("DEFINE template t AS (-1.5b, 1.5f) WIDTH 3, 3, 3", 1, 36, "3 widths for 2 lanes")]
        [TestCase("DEFINE template t AS (-1b, 1.5f) WIDTH 3", 1, 22, "overlap")]
        [TestCase("DEFINE template t AS (0) WIDTH 0", 1, 32, "wider than nothing")]
        [TestCase("DEFINE template t AS (0) WIDTH 3 SHOULDER -1", 1, 43, "narrower than nothing")]
        [TestCase("DEFINE template t AS ()", 1, 23, "number")]
        [TestCase("DEFINE template t AS (0c) WIDTH 3", 1, 24, "')'")]
        [TestCase("DEFINE road a FROM (0, 0), (40, 0)", 1, 35, "WITH a template")]
        [TestCase("DEFINE road a AS (0, 0)", 1, 15, "made FROM its points")]
        [TestCase("DEFINE street a FROM (0, 0), (40, 0)", 1, 8, "a template, a road or a line")]
        [TestCase("DEFINE road a FROM (0, 0), (40, 0) WITH three", 1, 41, "Nothing has the name 'three'")]
        [TestCase("DEFINE point p AS (0, 0)\nDEFINE road a FROM p, (4, 0) WITH p", 2, 35, "is a point, not a template")]
        [TestCase("DEFINE template t AS (0) WIDTH 3\nDROP t", 2, 6, "neither move nor be dropped")]
        [TestCase("DEFINE template t AS (0) WIDTH 3\nMOVE t BY (1, 0)", 2, 6, "neither move nor be dropped")]
        [TestCase("DEFINE template t AS (0) WIDTH 3\nDEFINE road a FROM t, (4, 0) WITH t", 2, 20, "a template")]
        public void AMistakeIsFoundWhereItIs(string text, int line, int column, string reason)
        {
            using var editor = new TdlEditor();
            var error = Assert.Throws<GdlException>(() => editor.Run(text));

            Assert.That((error.Line, error.Column), Is.EqualTo((line, column)), error.Message);
            Assert.That(error.Message, Does.Contain(reason));
            Assert.That((editor.Sentences.Count, editor.Names.Count, editor.Roads.Count), Is.EqualTo((0, 0, 0)));
        }

        // A name means what it was given to last. The roads that were drawn with it before stay as they are.
        [Test]
        public void ATemplateCanBeNamedAgain()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (40, 0) WITH two");
            editor.Run("DEFINE template two AS (0f) WIDTH 4\nDEFINE road b FROM (0, 50), (40, 50) WITH two");

            Assert.That(editor.Roads.Select(road => road.Lanes.Count), Is.EqualTo(new[] { 2, 1 }));
            Assert.That(editor.Sentences, Has.None.Contains("DEFINE template t1"));
            editor.Undo();
            Assert.That(editor.FindTemplate("two").Lanes.Count, Is.EqualTo(2));
            CheckSentences(editor);
        }

        // Roads --------------------
        // The example of the document.
        [Test]
        public void RoadsMeetAtAPointAndPartAgain()
        {
            using var editor = CreateEditor();
            editor.Run("DEFINE road a FROM (0, 0), (60, 0) WITH two\nDEFINE point c ON a AT 30\n"
                + "SPLIT a AT c INTO a, b");
            Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((2, 0)));

            editor.Run("DEFINE road d FROM c, (30, 40) WITH two");
            Assert.That(editor.Junctions.Single().Ends.Select(end => end.Avenue),
                Is.EquivalentTo(new[] { "a", "b", "d" }.SelectMany(editor.FindRoads)));
            editor.Run("MOVE c TO (28, 2)");
            Assert.That(((Node)editor.Find("c").Single()).Position, Is.EqualTo(new Vector2(28f, 2f)));
            BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());

            editor.Run("DROP d");
            Assert.That((editor.Roads.Count, editor.Junctions.Single().Ends.Count), Is.EqualTo((2, 2)));
            Assert.That(editor.Names, Is.EquivalentTo(new[] { "two", "four", "one", "a", "b", "c", "p1", "p2", "p3" }));
            CheckSentences(editor);
        }

        // One name stands for all parts of a road with bends, and each part gets a name that begins like its kind.
        [Test]
        public void ARoadCanHaveManyPoints()
        {
            using var editor = CreateEditor("DEFINE road ring FROM (0, 0), (50, 0), (50, 50) WITH four");

            Assert.That(editor.FindRoads("ring"), Is.EqualTo(editor.Roads));
            Assert.That(editor.Sentences[^1], Is.EqualTo(
                "DEFINE road ring FROM (0, 0), (50, 0), (50, 50) WITH four  -- r1, r2, p1, p2, p3"));
            Assert.That(editor.Junctions.Count, Is.EqualTo(1));
            editor.Run("MOVE ring BY (10, 5)");
            Assert.That(editor.Roads[0].Spine.GetPosition((0f, 0f)), Is.EqualTo(new Vector2(10f, 5f)));
            CheckSentences(editor);
        }

        // An ordinary line is still there for GDL, but nobody drives on it.
        [Test]
        public void ALineIsNoRoad()
        {
            using var editor = CreateEditor(
                "DEFINE line guide FROM (0, 0), (60, 0) WITH quadratic((30, 40))\n"
                + "DEFINE points g ON guide INTO 3\nDEFINE road a FROM g, (60, -40) WITH two");
            Assert.That((editor.Roads.Count, editor.FindRoads("guide").Count), Is.EqualTo((2, 0)));

            // The points follow the line, and so do the roads.
            var before = editor.Roads[0].Spine.GetPosition((0f, 0f));
            editor.Run("MOVE guide BY (0, 10)");
            Assert.That(editor.Roads[0].Spine.GetPosition((0f, 0f)), Is.EqualTo(before + new Vector2(0f, 10f)));
            editor.Undo();
            Assert.That(editor.Roads[0].Spine.GetPosition((0f, 0f)), Is.EqualTo(before));
            CheckSentences(editor);
        }

        // Refusals --------------------
        // Nothing of the text is done, also not the sentences before the wrong one.
        [TestCase("DEFINE road b FROM p2, (43, 3) WITH two", "b is 4.24 long, but needs")]
        [TestCase("MOVE p2 TO (0.5, 0)", "a is 0.5 long, but needs 1")]
        [TestCase("DEFINE road b FROM p2, (10, 8) WITH two", "less than 30 degrees", "at p2")]
        [TestCase("DEFINE road b FROM (90, 0), p4 WITH one", "No vehicle can go on between b", "at p4")]
        [TestCase("DEFINE point q ON a AT 20\nDEFINE road b FROM q, (20, 40) WITH two", "SPLIT a AT q")]
        [TestCase("DEFINE point q ON a AT 39.5\nSPLIT a AT q INTO a, b", "b is 0.5 long")]
        public void ATextThatLeavesNoRoadIsRefused(string text, params string[] reasons)
        {
            using var editor = CreateEditor(
                "DEFINE road a FROM (0, 0), (40, 0) WITH two\nDEFINE road o FROM (0, 80), (40, 80) WITH one");
            var (before, names) = (Describe(editor), editor.Names.ToArray());
            var error = Assert.Throws<GdlException>(() =>
                editor.Run("DEFINE road x FROM (200, 0), (300, 0) WITH two\n" + text));

            foreach (var reason in reasons) Assert.That(error.Message, Does.Contain(reason));
            Assert.That(Describe(editor), Is.EqualTo(before));
            Assert.That(editor.Names, Is.EquivalentTo(names));
            Assert.That(editor.Sentences.Count, Is.EqualTo(5));
            editor.Run("DEFINE road b FROM p2, (80, 10) WITH two");
            Assert.That(editor.Roads.Count, Is.EqualTo(3));
        }

        // Only the Junction goes with its point. The roads stay where they are, each with an end of its own.
        [TestCase("(30, 40)", 3, TestName = "AJunctionIsDropped")]
        [TestCase(null, 2, TestName = "ABendIsDropped")]
        public void APointIsDroppedWithoutItsRoads(string third, int count)
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (40, 0) WITH four\n"
                + "DEFINE road b FROM (80, -25), p2 WITH two");
            if (third != null) editor.Run($"DEFINE road c FROM p2, {third} WITH one");
            var (before, places) = (Describe(editor), FindPlaces());
            var junction = editor.Junctions.Single();
            Assert.That(editor.FindPoints(junction).Select(editor.GetName), Is.EqualTo(new[] { "p2" }));
            editor.Run("SINGLE DROP p2");

            Assert.That((editor.Roads.Count, editor.Junctions.Count, junction.IsDisposed),
                Is.EqualTo((count, 0, true)));
            Assert.That(editor.Find("p2"), Is.Empty);
            foreach (var (place, expected) in FindPlaces().Zip(places)) CheckNear(place, expected);
            Assert.That(editor.Roads.SelectMany(road => road.Lanes)
                .SelectMany(lane => lane.Next.Concat(lane.Previous)), Is.Empty);
            Assert.That(editor.Roads.Select(BrushHand.GetLine).SelectMany(line => new[] { line.From, line.To })
                .Distinct().Count(), Is.EqualTo(2 * count));
            CheckSentences(editor);

            // Each road goes its own way from now on.
            editor.Run("MOVE a BY (0, 100)");
            Assert.That(editor.Junctions, Is.Empty);
            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That(Describe(editor), Is.EqualTo(before));

            Vector2[] FindPlaces() => editor.Roads.SelectMany(road => road.Lanes)
                .SelectMany(lane => new[] { lane.Start.Position, lane.End.Position }).ToArray();
        }

        // Where no Junction is, the roads part at the same place. A road that is dropped as well needs no new end.
        [Test]
        public void RoadsPartWithoutAJunction()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (40, 0) WITH two\n"
                + "DEFINE road b FROM p2, (80, 0) WITH two");
            var before = Describe(editor);
            editor.Run("SINGLE DROP p2");
            Assert.That(editor.Sentences[^1], Is.EqualTo("SINGLE DROP p2  -- p4, p5"));
            Assert.That(new[] { "p4", "p5" }.Select(name => ((Node)editor.Find(name).Single()).Position),
                Is.All.EqualTo(new Vector2(40f, 0f)));
            Assert.That(editor.Roads[0].Lanes[1].Next, Is.Empty);
            editor.Undo();
            Assert.That(Describe(editor), Is.EqualTo(before));

            editor.Run("SINGLE DROP p2, b");
            Assert.That((editor.Roads.Count, editor.Names.Count(name => name[0] == 'p')), Is.EqualTo((1, 3)));
            CheckSentences(editor);
        }

        // Only the end counts, so points can move one after another through a place where nothing fits.
        [Test]
        public void ATextIsCheckedWhenAllOfItIsDone()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (40, 0) WITH two");
            Assert.Throws<GdlException>(() => editor.Run("MOVE p1 TO (40, 0)"));
            editor.Run("MOVE p1 TO (40, 0) MOVE p2 TO (80, 0)");

            Assert.That(editor.Roads.Single().Spine.GetPosition((0f, 1.5f)), Is.EqualTo(new Vector2(40f, -1.5f)));
            Assert.That(editor.Roads.Single().Spine.Length, Is.EqualTo(40f));
        }

        // Another Template --------------------
        // The road stands in the same place among the others, with the same name, and is joined with its neighbors as
        // if it had been drawn like that.
        [Test]
        public void ARoadGetsAnotherTemplate()
        {
            const string text = "DEFINE road a FROM (0, 0), (60, 0) WITH two\n"
                + "DEFINE road b FROM p2, (120, 0) WITH {0}\nDEFINE road c FROM p3, (120, 60) WITH two\n"
                + "DEFINE road d FROM p3, (180, -20) WITH four";
            using var editor = CreateEditor(string.Format(text, "two"));
            using var other = CreateEditor(string.Format(text, "four"));
            var (before, roads) = (Describe(editor), editor.Roads);
            var events = new List<string>();
            editor.Erased += road => events.Add($"-{(road == roads[1] ? "old" : "?")}");
            editor.Drawn += road => events.Add($"+{editor.Roads.ToList().IndexOf(road)}");
            editor.Run("APPLY four TO b");

            Assert.That(Describe(editor), Is.EqualTo(Describe(other)));
            Assert.That(editor.Roads.Select((road, i) => road == roads[i]),
                Is.EqualTo(new[] { true, false, true, true }));
            Assert.That(events, Is.EqualTo(new[] { "-old", "+1" }));
            BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());
            CheckSentences(editor);

            // The next one is split like any other.
            editor.Run("DEFINE point s ON b AT 25 SPLIT b AT s");
            Assert.That(editor.Roads.Select(road => road.Lanes.Count), Is.EqualTo(new[] { 2, 4, 4, 2, 4 }));
            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That(editor.Roads, Is.EqualTo(roads));
            Assert.That(Describe(editor), Is.EqualTo(before));
        }

        // Roads that branch off go on from the new lanes, as long as they still fit.
        [Test]
        public void ABranchStaysAtARoadWithAnotherTemplate()
        {
            using var editor = CreateEditor("DEFINE template ramp AS (0f) WIDTH 3 SHOULDER 1\n"
                + "DEFINE road a FROM (0, 0), (60, 0), (160, 0) WITH four\n"
                + "DEFINE point q ON r1 AT 0 FROM last SIDE 4.5\nDEFINE road d FROM q, (140, -40) WITH ramp");
            var before = Describe(editor);
            var ramp = editor.FindRoads("d").Single();
            Assert.That(ramp.Lanes[0].Previous.Count, Is.EqualTo(1));

            editor.Run("DEFINE template soft AS (-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 2 APPLY soft TO r1");
            Assert.That(editor.FindRoads("r1").Single().Shoulder, Is.EqualTo(2f));
            Assert.That(editor.FindRoads("d").Single(), Is.SameAs(ramp));
            Assert.That(ramp.Lanes[0].Previous.Single().Previous.Single().Avenue,
                Is.SameAs(editor.FindRoads("r1").Single()));
            BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());
            CheckSentences(editor);
            editor.Undo();
            Assert.That(Describe(editor), Is.EqualTo(before));

            var error = Assert.Throws<GdlException>(() => editor.Run("APPLY two TO r1"));
            Assert.That(error.Message, Does.Contain("has other lanes than"));
            error = Assert.Throws<GdlException>(() => editor.Run(
                "DEFINE template six AS (-4.5b, -1.5b, 1.5f, 4.5f, 7.5b) WIDTH 3 SHOULDER 1 APPLY six TO r1"));
            Assert.That(error.Message, Does.Contain("branches off across other lanes"));
            Assert.That(Describe(editor), Is.EqualTo(before));

            // Another lane that goes the same way leads to the ramp as well.
            editor.Run("DEFINE template six AS (-4.5b, -1.5b, 1.5f, 4.5f, 7.5f) WIDTH 3 SHOULDER 1 APPLY six TO r1");
            Assert.That(ramp.Lanes[0].Previous.Count, Is.EqualTo(2));
            BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());
        }

        [TestCase("APPLY wide TO a", "r2 is 14 long, but needs 16")]
        [TestCase("APPLY back TO o", "No vehicle can go on between o", "at p6")]
        [TestCase("APPLY two TO g", "only a road is made WITH")]
        public void ATemplateThatDoesNotFitIsRefused(string text, params string[] reasons)
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (28, 0), (28, 14) WITH two\n"
                + "DEFINE road b FROM p1, (0, 40) WITH two\nDEFINE a AS r1\n"
                + "DEFINE road o FROM (0, 80), (40, 80), (80, 80) WITH one DEFINE o AS r3\n"
                + "DEFINE line g FROM (0, 200), (9, 200)\n"
                + "DEFINE template wide AS (-7.5b, -4.5b, -1.5b, 1.5f, 4.5f, 7.5f) WIDTH 3 SHOULDER 1\n"
                + "DEFINE template back AS (0b) WIDTH 3 SHOULDER 0.5");
            var (before, count) = (Describe(editor), editor.Sentences.Count);
            // A tool knows it before.
            if (!text.EndsWith("g")) Assert.That(CanApply(editor, text.Split(' ')[1], text[^1..]), Is.False);
            var error = Assert.Throws<GdlException>(() => editor.Run(text));

            foreach (var reason in reasons) Assert.That(error.Message, Does.Contain(reason));
            Assert.That((Describe(editor), editor.Sentences.Count), Is.EqualTo((before, count)));
        }

        // Where no vehicle could go on before, another Template does not have to change that.
        [Test]
        public void ARoadWithoutAWayOnGetsATemplate()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (40, 0) WITH one\n"
                + "DEFINE road c FROM p2, (40, 60) WITH two\nDEFINE road b FROM (90, -20), p2 WITH one");
            editor.Run("DROP c");
            editor.Run("DEFINE template soft AS (0f) WIDTH 3 SHOULDER 2");
            Assert.That(CanApply(editor, "soft", "a"), Is.True);
            editor.Run("APPLY soft TO a");
            Assert.That(editor.Roads.Select(road => road.Shoulder), Is.EqualTo(new[] { 2f, 0.5f }));
        }

        // Curves --------------------
        // The Avenue goes along the curve, and leaves its points toward the bend.
        [Test]
        public void ARoadIsCurved()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (60, 60) WITH four, quadratic((60, 0))\n"
                + "DEFINE road b FROM p2, (60, 120) WITH four DEFINE road c FROM (-40, 0), p1 WITH four");
            var road = editor.FindRoads("a").Single();
            Assert.That(editor.Sentences[^3],
                Is.EqualTo("DEFINE road a FROM (0, 0), (60, 60) WITH four, quadratic((60, 0))  -- p1, p2"));
            Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((3, 0)), "both go straight on");
            Assert.That(road.Lanes.SelectMany(lane => lane.Next).Concat(road.Lanes.SelectMany(lane => lane.Previous))
                .Count(), Is.EqualTo(8));
            CheckNear(road.Spine.GetPosition((road.Spine.Length / 2f, 0f)), new Vector2(45f, 15f), 0.05f);
            Assert.That(road.Spine.Length, Is.EqualTo(97.4f).Within(0.1f));
            BrushHand.CheckGround(editor.Roads.ToArray());
            CheckSentences(editor);

            // Another point at the end only turns the road, and the bend stays.
            var before = Describe(editor);
            editor.Run("MOVE p2 TO (80, 50)");
            Assert.That(editor.Junctions, Has.Count.EqualTo(1));
            BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());
            editor.Run("MOVE a.handles[0] BY (5, -5) MOVE a BY (0, 10)");
            CheckSentences(editor);
            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That(Describe(editor), Is.EqualTo(before));
        }

        // Whatever it was before, only the line changes, and the road is the same one.
        [Test]
        public void ARoadIsBent()
        {
            using var editor = CreateEditor(
                "DEFINE road a FROM (0, 0), (60, 0) WITH two DEFINE road b FROM p2, (120, 0) WITH two");
            var (before, road) = (Describe(editor), editor.FindRoads("a").Single());
            editor.Run("APPLY quadratic((30, 30)) TO a");
            Assert.That((editor.FindRoads("a").Single(), editor.Junctions.Count), Is.EqualTo((road, 1)));
            using var other = CreateEditor("DEFINE road a FROM (0, 0), (60, 0) WITH two, quadratic((30, 30)) "
                + "DEFINE road b FROM p2, (120, 0) WITH two");
            Assert.That(Describe(editor), Is.EqualTo(Describe(other)));
            editor.Run("APPLY cubic((20, 0), (40, 0)) TO a");
            Assert.That((editor.Junctions.Count, road.Spine.Length), Is.EqualTo((0, 60f)));
            CheckSentences(editor);
            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That(Describe(editor), Is.EqualTo(before));

            // Another kind of road goes along the same curve.
            editor.Run("APPLY quadratic((30, 30)) TO a");
            var middle = road.Spine.GetPosition((20f, 0f));
            editor.Run("APPLY four TO a MOVE a.handles[0] TO (30, 30)");
            Assert.That(editor.FindRoads("a").Single().Lanes, Has.Count.EqualTo(4));
            Assert.That(editor.FindRoads("a").Single().Spine.Line.Hinges
                .Min(hinge => Vector2.Distance(hinge.Position, middle)), Is.LessThan(0.6f));
            CheckSentences(editor);
        }

        // Both halves together lie where the whole road did, and roads can meet there.
        [Test]
        public void ACurveIsSplit()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (80, 0) WITH four, quadratic((40, 60))");
            var spine = editor.FindRoads("a").Single().Spine;
            var places = Enumerable.Range(0, 81)
                .Select(i => spine.GetPosition((spine.Length * i / 80f, 4.5f))).ToArray();
            var before = Describe(editor);
            editor.Run("DEFINE point s ON a AT 35 SPLIT a AT s INTO a, b");
            Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((2, 0)));
            var halves = editor.Roads.SelectMany(road => road.Lanes.Last().Path.Hinges).ToArray();
            foreach (var place in places)
                Assert.That(halves.Min(hinge => Vector2.Distance(hinge.Position, place)), Is.LessThan(0.6f));
            BrushHand.CheckGround(editor.Roads.ToArray());

            editor.Run("DEFINE road c FROM s, (30, -40) WITH two");
            Assert.That(editor.Junctions.Single().Ends, Has.Count.EqualTo(3));
            BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());
            CheckSentences(editor);
            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That(Describe(editor), Is.EqualTo(before));
        }

        // What is left of the roads stays where it is when only the Junction goes, at one end or at both.
        [Test]
        public void ACurveKeepsItsWayWithoutItsJunctions()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (80, 0) WITH two, quadratic((40, 50))\n"
                + "DEFINE road b FROM p2, (120, 60) WITH two "
                + "DEFINE road c FROM p1, (-60, 0) WITH two, quadratic((-20, 40))");
            Assert.That(editor.Junctions, Has.Count.EqualTo(2));
            var ways = editor.Roads.Select(GetWay).ToArray();
            var before = Describe(editor);
            foreach (var text in new[] { "SINGLE DROP p2", "SINGLE DROP p1, p2" })
            {
                editor.Run(text);
                foreach (var (road, way) in editor.Roads.Zip(ways))
                    foreach (var (place, was) in GetWay(road).Zip(way)) CheckNear(place, was, 0.05f);
                CheckSentences(editor);
                Assert.That(editor.Undo(), Is.True);
                Assert.That(Describe(editor), Is.EqualTo(before));
            }

            static Vector2[] GetWay(Avenue road) => Enumerable.Range(0, 21)
                .Select(i => road.Spine.GetPosition((road.Spine.Length * i / 20f, 0f))).ToArray();
        }

        // Beside a curve, a road starts where the lanes are, also when the curve is bent afterwards.
        [Test]
        public void ARoadBranchesOffACurve()
        {
            using var editor = CreateEditor("DEFINE template ramp AS (0f) WIDTH 3 SHOULDER 1\n"
                + "DEFINE road a FROM (0, 0), (80, 0) WITH four, quadratic((40, 50))\n"
                + "DEFINE point s ON a AT 40 SPLIT a AT s INTO a, b\n"
                + "DEFINE point q ON a AT 0 FROM last SIDE 4.5\nDEFINE road d FROM q, (75, -60) WITH ramp, "
                + "quadratic((70, 10))");
            Check();
            var before = Describe(editor);
            editor.Run("MOVE a.handles[0] BY (-4, 6)");
            Check();
            CheckSentences(editor);
            editor.Undo();
            Assert.That(Describe(editor), Is.EqualTo(before));

            void Check()
            {
                var (source, point) = (BrushHand.GetLine(editor.FindRoads("a").Single()), editor.Find("q").Single());
                var way = source.To.Position - source.ShaperEntry.Handles[0].Position;
                CheckNear(((INode<Vector2>)point).Position, source.To.Position + GetRight(way) * 4.5f);
                Assert.That(editor.FindRoads("d").Single().Lanes[0].Previous.Count, Is.EqualTo(1));
                BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());
            }
        }

        // What a tool asks before is what the text can do, also for the road that branches off.
        [TestCase("(100, -18)"), TestCase("(94, -20)"), TestCase("(90, -24)"), TestCase("(84, -28)")]
        public void ItIsKnownWhetherARoadCanBeBent(string end)
        {
            using var editor = CreateEditor("DEFINE template ramp AS (0f) WIDTH 3 SHOULDER 1\n"
                + "DEFINE road a FROM (0, 0), (80, 0), (160, 0) WITH four\n"
                + "DEFINE point q ON r1 AT 0 FROM last SIDE 4.5 DEFINE road d FROM q, " + end + " WITH ramp");
            var (road, reasons) = (editor.Network.FindRoad(editor.FindRoads("r1").Single()), new List<string>());
            for (int x = 40; x <= 130; x += 9)
                for (int y = -90; y <= 90; y += 15)
                {
                    var shape = road.Line.Shape.Bend(0, new Vector2(x, y));
                    var (canBend, before) = (editor.Network.CanBend(road, shape), Describe(editor));
                    try
                    {
                        editor.Run($"APPLY quadratic(({x}, {y})) TO r1");
                        Assert.That(canBend, Is.True, $"{x} {y}");
                        editor.Undo();
                    }
                    catch (GdlException error)
                    {
                        Assert.That(canBend, Is.False, $"{x} {y}: {error.Message}");
                        reasons.Add(error.Message);
                    }
                    Assert.That(Describe(editor), Is.EqualTo(before));
                }

            Assert.That(reasons, Has.Some.Contains("30 degrees").And.Some.Contains("turns with a radius"));
            Assert.That(reasons.Count, Is.InRange(10, 130));
        }

        // The inner edge of the pavement needs a turn of its own.
        [TestCase("DEFINE road c FROM (0, 0), (20, 0) WITH four, quadratic((10, 60))",
            "c turns with a radius of 1.67, but its lanes need 8")]
        [TestCase("APPLY quadratic((30, -185)) TO a", "a turns with a radius of 4.86, but its lanes need 5")]
        [TestCase("MOVE b.handles[0] TO (112, 20)", "b turns with a radius of")]
        [TestCase("APPLY four TO b", "b turns with a radius of 7.07, but its lanes need 8")]
        [TestCase("APPLY quadratic((70, 0)) TO a", "a turns with a radius of 0, but")]
        [TestCase("APPLY quadratic((59, 14)) TO a", "Two roads are less than 30 degrees from each other at p2")]
        [TestCase("DEFINE road d FROM p1, (0, 9) WITH two, quadratic((0.5, 4.5))", "d is 9.02 long, but needs")]
        public void ACurveThatDoesNotFitIsRefused(string text, string reason)
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (60, 0) WITH two\n"
                + "DEFINE road e FROM p2, (60, 60) WITH two\n"
                + "DEFINE road b FROM (100, 0), (110, 10) WITH two, quadratic((110, 0))");
            var (before, names) = (Describe(editor), editor.Names.ToArray());
            var error = Assert.Throws<GdlException>(() => editor.Run(text));
            Assert.That(error.Message, Does.Contain(reason));
            Assert.That((Describe(editor), editor.Names), Is.EqualTo((before, names)));
        }

        // As tight as the lanes allow, and also when the lanes only lie on one side.
        [TestCase(0), TestCase(1), TestCase(2)]
        public void ACurveThatFitsHasItsGround(int seed)
        {
            var random = new Random(seed);
            var (fits, tight) = (0, 0);
            while (fits < 25)
            {
                var (bend, end) = (Pick(), Pick());
                var template = random.Next(4) switch
                {
                    0 => "two", 1 => "four", 2 => "one", _ => "side",
                };
                using var editor = CreateEditor("DEFINE template side AS (3f, 6f) WIDTH 3 SHOULDER 1");
                try
                {
                    editor.Run($"DEFINE road a FROM (0, 0), {Write(end)} WITH {template}, quadratic({Write(bend)})");
                }
                catch (GdlException error)
                {
                    Assert.That(error.Message, Does.Contain("turns with a radius").Or.Contain("long, but needs"));
                    tight++;
                    continue;
                }

                fits++;
                BrushHand.CheckGround(editor.Roads.ToArray());
                // Each half fits as well.
                var length = editor.Roads.Single().Spine.Length;
                if (length < 4f) continue;
                editor.Run(FormattableString.Invariant($"DEFINE point s ON a AT {length * 0.4f:0.0} SPLIT a AT s"));
                Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((2, 0)));
            }

            Assert.That(tight, Is.GreaterThan(5));
            Vector2 Pick() => new(random.Next(-40, 41), random.Next(-40, 41));
            static string Write(Vector2 place) => FormattableString.Invariant($"({place.X}, {place.Y})");
        }

        private static bool CanApply(TdlEditor editor, string template, string road) => editor.Network.CanApply(
            editor.Network.FindRoad(editor.FindRoads(road).Single()), editor.FindTemplate(template));

        // Undo --------------------
        // The same Avenue comes back with the lanes that it had, and is joined with the others again.
        [Test]
        public void AnErasedRoadComesBack([Values("DROP b", "SINGLE DROP b", "DROP p2")] string text)
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (40, 0) WITH two\n"
                + "DEFINE road b FROM p2, (80, 0) WITH two\nDEFINE road c FROM (120, 30), p3 WITH two");
            var (before, roads, lanes) = (Describe(editor), editor.Roads, editor.Roads[1].Lanes.ToArray());
            var events = new List<string>();
            editor.Erased += road => events.Add($"-{roads.ToList().IndexOf(road)}");
            editor.Drawn += road => events.Add($"+{roads.ToList().IndexOf(road)}");

            editor.Run(text);
            Assert.That(editor.Roads.Contains(roads[1]), Is.False);
            Assert.That((roads[1].IsDisposed, editor.Junctions.Count), Is.EqualTo((false, 0)));
            Assert.That(lanes.SelectMany(lane => lane.Next.Concat(lane.Previous)), Is.Empty);
            Assert.That(editor.Undo(), Is.True);

            Assert.That(editor.Roads, Is.EqualTo(roads));
            Assert.That(roads[1].Lanes, Is.EqualTo(lanes));
            Assert.That(Describe(editor), Is.EqualTo(before));
            Assert.That(events, Is.EqualTo(text == "DROP p2"
                ? new[] { "-0", "-1", "+0", "+1" } : new[] { "-1", "+1" }));
        }

        // When a dropped road cannot come back any more, it ends for good.
        [Test]
        public void ADroppedRoadEndsAtLast()
        {
            var editor = CreateEditor("DEFINE road a FROM (0, 0), (40, 0) WITH two\n"
                + "DEFINE road b FROM p2, (40, 40) WITH two");
            var (first, second) = (editor.Roads[0], editor.Roads[1]);
            editor.Run("DROP b");
            editor.HistoryLimit = 0;
            Assert.That((first.IsDisposed, second.IsDisposed), Is.EqualTo((false, true)));
            Assert.That(editor.Undo(), Is.False);

            editor.HistoryLimit = 10;
            editor.Run("DEFINE road c FROM p2, (40, 40) WITH two\nDROP a");
            editor.Dispose();
            Assert.That((first.IsDisposed, editor.Roads.Single().IsDisposed), Is.EqualTo((true, false)));
        }

        // A click is one text, however many sentences it needs, and the next road goes on from the point before again.
        [Test]
        public void AClickIsUndoneAsAWhole()
        {
            var pointed = default(Detection<Vector2>);
            using var editor = new TdlEditor();
            using var brush = new Brush(BrushHand.TwoWay, () => pointed, editor);
            brush.Creator.Begin();
            Click(new Vector2(0f, 0f));
            Click(new Vector2(100f, 0f));
            brush.Creator.Cancel();
            Click(new Vector2(40f, 60f));
            var (anchor, before) = (brush.Creator.AnchorNode, Describe(editor));
            Click(new Vector2(40f, 1f), BrushHand.GetLine(editor.Roads[0]));

            Assert.That(editor.Sentences, Is.EqualTo(new[]
            {
                "DEFINE point p1 AS (0, 0)", "DEFINE point p2 AS (100, 0)",
                "DEFINE template t1 AS (-1.5b, 1.5f) WIDTH 3 SHOULDER 1", "DEFINE road r1 FROM p1, p2 WITH t1",
                "DEFINE point p3 AS (40, 60)", "DEFINE point p4 ON r1 AT 40", "SPLIT r1 AT p4 INTO r1, r2",
                "DEFINE road r3 FROM p3, p4 WITH t1",
            }));
            Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((3, 1)));
            CheckSentences(editor);
            Assert.That(editor.Undo(), Is.True);
            Assert.That(brush.Creator.AnchorNode, Is.SameAs(anchor));
            Assert.That(Describe(editor), Is.EqualTo(before));

            void Click(Vector2 place, Segment road = null)
            {
                pointed = new Detection<Vector2>(place, segment: road);
                brush.Creator.Update();
                Assert.That(brush.Creator.TryConfirm(out _), Is.True);
            }
        }

        // Without a sentence, so that a drag shows its way and is one text in the end.
        [Test]
        public void APointIsDraggedBeforeItsText()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (40, 0), (80, 0) WITH two");
            var (point, before) = ((Node)editor.Find("p2").Single(), Describe(editor));
            foreach (var y in new[] { 5f, 10f, 15f })
                Assert.That(editor.TryMove(point, new Vector2(40f, y)), Is.True);
            Assert.That((editor.Junctions.Count, editor.Sentences.Count), Is.EqualTo((1, 4)));

            Assert.That(editor.TryMove(point, new Vector2(40f, 0f)), Is.True);
            editor.Run("MOVE p2 TO (40, 15)");
            Assert.That(editor.Junctions.Count, Is.EqualTo(1));
            Assert.That(editor.Undo(), Is.True);
            Assert.That(Describe(editor), Is.EqualTo(before));
        }

        // Others --------------------
        // Whoever hears of a road can already use the editor, and everything about the text is done.
        [Test]
        public void TheRoadsAreThereBeforeAnybodyHearsOfIt()
        {
            using var editor = CreateEditor();
            var heard = new List<string>();
            editor.Drawn += _ => heard.Add($"drawn {editor.Roads.Count}");
            editor.Joined += junction => heard.Add($"joined {junction.Ends.Count}");
            editor.Added += thing => heard.Add($"added {editor.GetName(thing)} {editor.Roads.Count}");
            editor.Changed += () => heard.Add("changed");
            editor.Run("DEFINE road a FROM (0, 0), (40, 0), (40, 40) WITH two");

            Assert.That(heard, Is.EqualTo(new[]
            {
                "drawn 2", "drawn 2", "joined 2", "added p1 2", "added p2 2", "added p3 2", "added r1 2", "added r2 2",
                "changed",
            }));
        }

        // Lanes that were edited by hand belong to the road from then on, and go over to both halves.
        [Test]
        public void ASplitRoadKeepsItsOwnLanes()
        {
            using var editor = CreateEditor("DEFINE road a FROM (0, 0), (60, 0) WITH four");
            var road = editor.Roads.Single();
            road.RemoveLane(road.Lanes[0]);
            editor.Run("DEFINE point c ON a AT 20 SPLIT a AT c INTO a, b");
            Assert.That(editor.FindRoads("b").Single().Lanes.Select(lane => lane.Width), Is.EqualTo(new[] { W, W, W }));

            road.Split(road.Lanes[1], 10f);
            var error = Assert.Throws<GdlException>(() => editor.Run("DEFINE point d ON a AT 5 SPLIT a AT d"));
            Assert.That(error.Message, Does.Contain("The lanes of a do not all go through"));
            error = Assert.Throws<GdlException>(() => editor.Run("APPLY two TO b APPLY two TO a"));
            Assert.That(error.Message, Does.Contain("The lanes of a do not all go through, so it cannot get others"));
            editor.Run("APPLY two TO b");
            Assert.That(editor.FindRoads("b").Single().Lanes.Count, Is.EqualTo(2));
        }
    }
}
