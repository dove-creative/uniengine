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
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    // Roads that branch off some lanes of another one, which keeps its lanes.
    [TestFixture, Category("UniTraffic")]
    public class BranchTests
    {
        private const float StopWidth = 0.6f;
        private const string Exit =
            "DEFINE point q ON a AT 0 FROM last SIDE 4.5\nDEFINE road d FROM q, (80, -40) WITH out";

        // Two lanes each way through (0, 0), which is the point c, from a into b.
        private static TdlEditor CreateRoad(bool goesOn = true) => CreateEditor(
            "DEFINE road a FROM (-100, 0), (100, 0) WITH four\nDEFINE point c ON a AT 100\n"
            + $"SPLIT a AT c INTO a, b{(goesOn ? "" : "\nDROP b, p2")}\n"
            + "DEFINE template out AS (0f) WIDTH 3 SHOULDER 1\nDEFINE template into AS (0b) WIDTH 3 SHOULDER 1\n"
            + "DEFINE template right AS (-1.5f, 1.5f) WIDTH 3 SHOULDER 1\n"
            + "DEFINE template left AS (-1.5b, 1.5b) WIDTH 3 SHOULDER 1\n");

        private static string Write(Vector2 place) =>
            FormattableString.Invariant($"({MathF.Round(place.X, 3)}, {MathF.Round(place.Y, 3)})");

        // Counterclockwise from the right, in degrees.
        private static Vector2 GetPlace(float angle, float length = 80f) =>
            new Vector2(MathF.Cos(angle * MathF.PI / 180f), MathF.Sin(angle * MathF.PI / 180f)) * length;

        private static void CheckGround(TdlEditor editor) =>
            BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());

        private static Avenue Find(TdlEditor editor, string name) => editor.FindRoads(name).Single();
        private static Vector2 FindPlace(TdlEditor editor, string name) =>
            ((INode<Vector2>)editor.Find(name).Single()).Position;

        // The lines of the only Junction by their materials, without the outer ones.
        private static RoadMaterial[] FindLines(TdlEditor editor)
        {
            using var designs = new DesignManager();
            foreach (var road in editor.Roads) designs.Add(road);
            foreach (var junction in editor.Junctions) designs.Add(junction);
            designs.Update();
            var lines = designs.GetDesign(editor.Junctions.Single()).Lines;
            Assert.That(lines.Select(line => line.Width), Is.All.LessThan(StopWidth));
            return lines.Where(line => !line.IsOuter).Select(line => line.Material).OrderBy(each => each).ToArray();
        }

        // Ways --------------------
        // The lane has two ways to go on, and nothing else is different for the road. No vehicle has to stop.
        [Test]
        public void ARampLeavesTheOuterLane(
            [Values(15f, 17f, 20f, 30f, 45f, 60f, 90f)] float angle, [Values] bool isRight)
        {
            using var editor = CreateRoad();
            var start = new Vector2(0f, isRight ? -4.5f : 4.5f);
            var end = start + GetPlace(isRight ? -angle : 180f - angle);
            editor.Run($"DEFINE point q ON {(isRight ? "a AT 0 FROM last SIDE 4.5" : "b AT 0 SIDE -4.5")}\n"
                + $"DEFINE road d FROM q, {Write(end)} WITH out");

            var (a, b, d) = (Find(editor, "a"), Find(editor, "b"), Find(editor, "d"));
            var (from, to, lane) = isRight ? (a, b, 3) : (b, a, 0);
            Assert.That(BrushHand.FindNext(from.Lanes[lane]), Is.EquivalentTo(new[] { to.Lanes[lane], d.Lanes[0] }));
            for (int i = 0; i < 4; i++)
                if (i != lane) Assert.That(BrushHand.FindNext((i < 2 ? b : a).Lanes[i]),
                    Is.EqualTo(new[] { (i < 2 ? a : b).Lanes[i] }));
            CheckNear(FindPlace(editor, "q"), start);
            Assert.That(FindLines(editor),
                Is.EqualTo(new[] { RoadMaterial.WhiteDashed, RoadMaterial.WhiteDashed, RoadMaterial.Yellow }));
            CheckGround(editor);
            CheckSentences(editor);
        }

        // Drawn toward where the vehicles come from, the ramp brings others to the lane.
        [Test]
        public void ARampJoinsTheOuterLane([Values(15f, 40f, 90f)] float angle)
        {
            using var editor = CreateRoad();
            editor.Run("DEFINE point q ON b AT 0 SIDE 4.5\n"
                + $"DEFINE road d FROM q, {Write(new Vector2(0f, -4.5f) + GetPlace(180f + angle))} WITH into");

            var (a, b, d) = (Find(editor, "a"), Find(editor, "b"), Find(editor, "d"));
            foreach (var lane in new[] { a.Lanes[3], d.Lanes[0] })
                Assert.That(BrushHand.FindNext(lane), Is.EqualTo(new[] { b.Lanes[3] }));
            Assert.That(FindLines(editor).Length, Is.EqualTo(3));
            CheckGround(editor);
        }

        // One lane leaves from an inner one, and the vehicles of all lanes between it and its side can go there. The road
        // itself stays as it is.
        [Test]
        public void ARampLeavesAnInnerLane([Values(30f, 45f, 60f, 90f)] float angle, [Values] bool isRight)
        {
            using var editor = CreateRoad();
            var start = new Vector2(0f, isRight ? -1.5f : 1.5f);
            editor.Run($"DEFINE point q ON {(isRight ? "a AT 0 FROM last SIDE 1.5" : "b AT 0 SIDE -1.5")}\n"
                + $"DEFINE road d FROM q, {Write(start + GetPlace(isRight ? -angle : 180f - angle))} WITH out");

            var (a, b, d) = (Find(editor, "a"), Find(editor, "b"), Find(editor, "d"));
            var (from, to, lanes) = isRight ? (a, b, new[] { 2, 3 }) : (b, a, new[] { 0, 1 });
            foreach (var lane in lanes) Assert.That(BrushHand.FindNext(from.Lanes[lane]),
                Is.EquivalentTo(new[] { to.Lanes[lane], d.Lanes[0] }));
            foreach (var lane in Enumerable.Range(0, 4).Except(lanes))
                Assert.That(BrushHand.FindNext(to.Lanes[lane]), Is.EqualTo(new[] { from.Lanes[lane] }));
            Assert.That((d.Lanes.Count, d.Lanes[0].Previous.Count), Is.EqualTo((1, 2)));
            Assert.That(FindLines(editor),
                Is.EqualTo(new[] { RoadMaterial.WhiteDashed, RoadMaterial.WhiteDashed, RoadMaterial.Yellow }));
            CheckGround(editor);
            CheckSentences(editor);
            var before = Describe(editor);
            editor.Run("DROP d");
            Assert.That(editor.Junctions, Is.Empty);
            editor.Undo();
            Assert.That(Describe(editor), Is.EqualTo(before));
        }

        // Vehicles that come in there can take each of these lanes.
        [Test]
        public void ARampJoinsAnInnerLane([Values(40f, 90f)] float angle)
        {
            using var editor = CreateRoad();
            editor.Run("DEFINE point q ON b AT 0 SIDE 1.5\n"
                + $"DEFINE road d FROM q, {Write(new Vector2(0f, -1.5f) + GetPlace(180f + angle))} WITH into");

            var (b, d) = (Find(editor, "b"), Find(editor, "d"));
            Assert.That(BrushHand.FindNext(d.Lanes[0]), Is.EquivalentTo(new[] { b.Lanes[2], b.Lanes[3] }));
            CheckGround(editor);
        }

        // On a road that only goes one way, the middle lane can leave on both sides, with the other lane there.
        [Test]
        public void TheSideDecidesWhichLanesLeave()
        {
            using var editor = CreateEditor("DEFINE template way AS (-3f, 0f, 3f) WIDTH 3 SHOULDER 1\n"
                + "DEFINE road a FROM (-100, 0), (100, 0) WITH way\nDEFINE point c ON a AT 100\nSPLIT a AT c INTO a, b\n"
                + "DEFINE point q ON a AT 0 FROM last SIDE 0\nDEFINE road d FROM q, (60, -60) WITH one");
            var a = Find(editor, "a");
            Check(1, 2);
            editor.Run($"MOVE {editor.GetName(BrushHand.GetLine(Find(editor, "d")).To)} TO (60, 60)");
            Check(0, 1);
            editor.Undo();
            Check(1, 2);

            void Check(params int[] lanes)
            {
                Assert.That(Enumerable.Range(0, 3).Where(lane =>
                    BrushHand.FindNext(a.Lanes[lane]).Contains(Find(editor, "d").Lanes[0])), Is.EqualTo(lanes));
                CheckGround(editor);
            }
        }

        // Where the road ends, the lane beside it is left for another branch.
        [Test]
        public void AnInnerLaneLeavesAloneAtAnEnd()
        {
            using var editor = CreateRoad(false);
            editor.Run("DEFINE point q ON a AT 0 FROM last SIDE 1.5 DEFINE road d FROM q, (80, -40) WITH out");
            var a = Find(editor, "a");
            Assert.That((BrushHand.FindNext(a.Lanes[2]).Length, BrushHand.FindNext(a.Lanes[3]).Length),
                Is.EqualTo((1, 0)));
        }

        // Two lanes leave together. The line between them only begins behind the Junction, because it would lie on a
        // lane that goes on.
        [Test]
        public void TwoLanesLeaveTogether()
        {
            using var editor = CreateRoad();
            editor.Run("DEFINE point q ON a AT 0 FROM last SIDE 3\nDEFINE road d FROM q, (80, -40) WITH right");

            var (a, b, d) = (Find(editor, "a"), Find(editor, "b"), Find(editor, "d"));
            for (int i = 0; i < 2; i++)
                Assert.That(BrushHand.FindNext(a.Lanes[i + 2]),
                    Is.EquivalentTo(new[] { b.Lanes[i + 2], d.Lanes[i] }));
            Assert.That(FindLines(editor).Length, Is.EqualTo(3));
            CheckGround(editor);
        }

        // Ramps on both sides, and one behind the other.
        [Test]
        public void ManyRampsBranchOffAtAPoint()
        {
            using var editor = CreateRoad();
            editor.Run(Exit + "\nDEFINE road e FROM q, (40, -80) WITH out\nDEFINE point s ON b AT 0 SIDE -4.5\n"
                + "DEFINE road f FROM s, (-80, 40) WITH out");
            Assert.That(editor.Junctions.Single().Ends.Count, Is.EqualTo(5));
            Assert.That(BrushHand.FindNext(Find(editor, "a").Lanes[3]).Length, Is.EqualTo(3));
            CheckGround(editor);

            // The one that comes in would cross the ones that leave.
            Assert.That(Assert.Throws<GdlException>(() => editor.Run(
                "DEFINE point r ON b AT 0 SIDE 4.5 DEFINE road g FROM r, (-60, -60) WITH into")).Message,
                Does.Contain("across other lanes"));
            // Farther ahead there is room for it.
            editor.Run("DROP d, e, q\nDEFINE point r ON b AT 0 SIDE 4.5 DEFINE road g FROM r, (-60, -60) WITH into");
            CheckGround(editor);
            CheckSentences(editor);
        }

        // Every lane goes on into one of both branches, and the center line parts between them.
        [Test]
        public void ARoadEndsInTwoBranches([Values(10f, 30f)] float angle)
        {
            using var editor = CreateRoad(false);
            editor.Run("DEFINE point q ON a AT 0 FROM last SIDE 3 DEFINE point s ON a AT 0 FROM last SIDE -3\n"
                + $"DEFINE road d FROM q, {Write(new Vector2(0f, -3f) + GetPlace(-angle))} WITH right\n"
                + $"DEFINE road e FROM s, {Write(new Vector2(0f, 3f) + GetPlace(angle))} WITH left");

            var (a, d, e) = (Find(editor, "a"), Find(editor, "d"), Find(editor, "e"));
            for (int i = 0; i < 2; i++)
            {
                Assert.That(BrushHand.FindNext(a.Lanes[i + 2]), Is.EqualTo(new[] { d.Lanes[i] }));
                Assert.That(BrushHand.FindNext(e.Lanes[i]), Is.EqualTo(new[] { a.Lanes[i] }));
            }
            Assert.That(FindLines(editor), Is.EqualTo(new[]
            {
                RoadMaterial.WhiteDashed, RoadMaterial.WhiteDashed, RoadMaterial.Yellow, RoadMaterial.Yellow,
                // Along the hatching between both.
                RoadMaterial.Yellow, RoadMaterial.Yellow,
            }));
            CheckGround(editor);
            CheckSentences(editor);
        }

        // Straight ahead no Junction is needed, whatever the Spines are beside each other.
        [Test]
        public void ABranchGoesStraightOn()
        {
            using var editor = CreateRoad(false);
            editor.Run("DEFINE point q ON a AT 0 FROM last SIDE 3 DEFINE road d FROM q, (80, -3) WITH right");

            Assert.That(editor.Junctions, Is.Empty);
            for (int i = 0; i < 2; i++)
                Assert.That(Find(editor, "a").Lanes[i + 2].Next, Is.EqualTo(new[] { Find(editor, "d").Lanes[i] }));
            CheckGround(editor);
            // Another road goes on from the point itself, and has all lanes.
            editor.Run("DROP d, q DEFINE road e FROM c, (80, 0) WITH four");
            Assert.That(Find(editor, "a").Lanes[3].Next, Is.EqualTo(new[] { Find(editor, "e").Lanes[3] }));
        }

        // The example of the document.
        [Test]
        public void ARampIsWritten()
        {
            using var editor = new TdlEditor();
            editor.Run("DEFINE template four AS (-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1\n"
                + "DEFINE template ramp AS (0f) WIDTH 3 SHOULDER 1\n"
                + "DEFINE road a FROM (0, 0), (100, 0) WITH four\nDEFINE point c ON a AT 40\n"
                + "SPLIT a AT c INTO a, b\nDEFINE point q ON a AT 0 FROM last SIDE 4.5\n"
                + "DEFINE road d FROM q, (90, -30) WITH ramp");

            Assert.That(BrushHand.FindNext(Find(editor, "a").Lanes[3]).Select(lane => lane.Avenue),
                Is.EquivalentTo(new[] { Find(editor, "b"), Find(editor, "d") }));
            CheckGround(editor);
        }

        // Mistakes --------------------
        [TestCase("a AT 0 FROM last SIDE 4.5", "(80, -40)", "into", "has other lanes")]
        [TestCase("a AT 0 FROM last SIDE 4", "(80, -40)", "out", "has other lanes")]
        [TestCase("a AT 0 FROM last SIDE 4.5", "(80, -40)", "right", "has other lanes")]
        [TestCase("a AT 0 FROM last SIDE 1.5", "(80, 40)", "out", "across other lanes")]
        [TestCase("a AT 0 FROM last SIDE 4.5", "(80, 40)", "out", "across other lanes")]
        [TestCase("a AT 0 FROM last SIDE 4.5", "(12, -12)", "out", "with its corners")]
        [TestCase("a AT 40 SIDE 4", "(80, -40)", "out", "has other lanes")]
        [TestCase("a AT 40 SIDE 1.5", "(80, 40)", "out", "across other lanes")]
        [TestCase("a AT 40 SIDE 4.5", "(-57, -8)", "out", "no room")]
        [TestCase("a AT 4 SIDE 4.5", "(-90, -80)", "out", "no room")]
        [TestCase("a AT 0 FROM last SIDE 4.5", "c", "out", "would end where it starts")]
        public void ABranchIsRefused(string place, string end, string template, string reason)
        {
            using var editor = CreateRoad();
            var before = Describe(editor);
            var error = Assert.Throws<GdlException>(() => editor.Run(
                $"DEFINE point q ON {place} DEFINE road d FROM q, {end} WITH {template}"));

            Assert.That(error.Message, Does.Contain(reason));
            Assert.That(Describe(editor), Is.EqualTo(before));
        }

        // Other roads can cross at a point, or branch off there, but not both.
        [Test]
        public void ACrossingHasNoBranches()
        {
            using var editor = CreateRoad();
            editor.Run("DEFINE road t FROM c, (0, 60) WITH two");
            Assert.That(Assert.Throws<GdlException>(() => editor.Run(Exit)).Message, Does.Contain("More than two"));
            editor.Run("DROP t " + Exit);
            Assert.That(Assert.Throws<GdlException>(() => editor.Run("DEFINE road t FROM c, (0, 60) WITH two")).Message,
                Does.Contain("More than two"));

            // Where the ramp has only just begun, it has no lanes for another one yet.
            Assert.That(Assert.Throws<GdlException>(() => editor.Run(
                "DEFINE point s ON d AT 0 SIDE 0 DEFINE road e FROM s, (0, -80) WITH out")).Message,
                Does.Contain("has only just branched off"));
            Assert.That(Assert.Throws<GdlException>(() => editor.Run(
                "DEFINE line l FROM (0, 90), (9, 90) DEFINE point s ON l AT 3 SIDE 1")).Message,
                Does.Contain("No point can be attached"));
        }

        // Edit --------------------
        // Whatever moves the road also moves the ramp, and the road behind the ramp sees it from another side.
        [Test]
        public void ARampFollowsItsRoad()
        {
            using var editor = CreateRoad();
            editor.Run(Exit + "\nDEFINE road e FROM p3, (160, -80) WITH out");
            Assert.That(editor.Junctions.Count, Is.EqualTo(1));

            editor.Run("MOVE p1 TO (-100, 30)");
            var way = Vector2.Normalize(new Vector2(100f, -30f));
            CheckNear(FindPlace(editor, "q"), GetRight(way) * 4.5f);
            CheckNear(BrushHand.GetLine(Find(editor, "d")).From.Position, FindPlace(editor, "q"));
            CheckGround(editor);
            CheckSentences(editor);
            var moved = Describe(editor);
            editor.Undo();

            // The same without a sentence.
            Assert.That(editor.TryMove((Node)editor.Find("p1").Single(), new Vector2(-100f, 30f)), Is.True);
            Assert.That(Describe(editor), Is.EqualTo(moved));
            Assert.That(editor.TryMove((Node)editor.Find("c").Single(), new Vector2(5f, 8f)), Is.True);
            CheckGround(editor);
            // The end of the ramp cannot go to the other side of the road, or too near to its start.
            foreach (var place in new[] { new Vector2(80f, 40f), new Vector2(10f, -8f) })
                Assert.That(editor.TryMove((Node)editor.Find("p3").Single(), place), Is.False, $"{place}");
        }

        // The ramp stays at the end of the rear part.
        [Test]
        public void ARoadWithARampIsSplit()
        {
            using var editor = CreateRoad();
            editor.Run(Exit);
            var ramp = Find(editor, "d");
            editor.Run("DEFINE point s ON a AT 50 SPLIT a AT s INTO a, a2\nDEFINE point u ON d AT 40 SPLIT d AT u");

            Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((5, 1)));
            Assert.That(BrushHand.FindNext(Find(editor, "a2").Lanes[3]), Does.Contain(ramp.Lanes[0]));
            Assert.That(ramp.Lanes[0].Next.Count, Is.EqualTo(1));
            CheckGround(editor);
            CheckSentences(editor);
        }

        [TestCase("DROP d", 2, 0, TestName = "TheRampIsDropped")]
        [TestCase("SINGLE DROP a", 2, 0, TestName = "TheRoadIsDroppedAlone")]
        [TestCase("DROP a", 1, 0, TestName = "TheRoadIsDroppedWithItsRamp")]
        [TestCase("DROP b", 2, 1, TestName = "TheRoadBehindIsDropped")]
        [TestCase("SINGLE DROP q", 3, 0, TestName = "TheRampComesOff")]
        public void SomethingIsDropped(string text, int roads, int junctions)
        {
            using var editor = CreateRoad();
            editor.Run(Exit);
            var before = Describe(editor);
            editor.Run(text);

            Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((roads, junctions)));
            CheckGround(editor);
            CheckSentences(editor);
            Assert.That(editor.Undo(), Is.True);
            Assert.That(Describe(editor), Is.EqualTo(before));
        }

        // All three roads end where the Junction has begun, whatever is said first.
        [Test]
        public void TheJunctionOfARampIsDropped([Values] bool isReversed)
        {
            using var editor = CreateRoad();
            editor.Run(Exit);
            var (before, places) = (Describe(editor), FindPlaces());
            var points = editor.FindPoints(editor.Junctions.Single()).Select(editor.GetName).ToArray();
            Assert.That(points, Is.EqualTo(new[] { "c", "q" }));
            editor.Run($"SINGLE DROP {string.Join(", ", isReversed ? points.Reverse() : points)}");

            Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((3, 0)));
            foreach (var (place, expected) in FindPlaces().Zip(places)) CheckNear(place, expected);
            Assert.That(editor.Roads.SelectMany(road => road.Lanes).SelectMany(lane => lane.Next), Is.Empty);
            CheckSentences(editor);
            editor.Undo();
            Assert.That(Describe(editor), Is.EqualTo(before));
            Assert.That(editor.FindPoints(new Junction()), Is.Empty);

            Vector2[] FindPlaces() => editor.Roads.SelectMany(road => road.Lanes)
                .SelectMany(lane => new[] { lane.Start.Position, lane.End.Position }).ToArray();
        }

        // Someone else ends the road, and the ramp has all of its length again.
        [Test]
        public void ARampStaysWithoutItsRoad()
        {
            using var editor = CreateRoad();
            editor.Run(Exit);
            Find(editor, "a").Dispose();

            var ramp = Find(editor, "d");
            Assert.That((editor.Roads.Count, editor.Junctions.Count), Is.EqualTo((2, 0)));
            Assert.That(ramp.Spine.Length, Is.EqualTo(BrushHand.GetLine(ramp).Length).Within(1e-4f));
            editor.Run("MOVE p3 BY (5, 5)");
            CheckGround(editor);
        }

        // Brush --------------------
        // The whole of it is one text, and the next roads have the same lanes.
        [Test]
        public void LanesArePickedAndDrawnFrom()
        {
            var hand = new BrushHand(BrushHand.Wide);
            hand.Click(-30f, 0f);
            hand.Click(100f, 0f);
            hand.Lift();
            var (road, editor) = (hand.Roads[0], hand.Brush.Editor);
            var count = editor.Sentences.Count;

            hand.Pick(road, 60f, road.Lanes[3]);
            Assert.That(hand.Click(110f, -50f), Is.True);
            Assert.That(editor.Sentences.Skip(count), Is.EqualTo(new[]
            {
                "DEFINE point p3 ON r1 AT 60 SIDE 4.5", "DEFINE template t2 AS (0f) WIDTH 3 SHOULDER 1",
                "DEFINE road r2 FROM p3, (110, -50) WITH t2  -- p4",
            }));
            Assert.That((hand.Brush.Lanes, hand.Brush.Template), Is.EqualTo(((LanePick)null, BrushHand.Wide)));
            Assert.That(hand.Click(180f, -50f), Is.True);
            Assert.That(hand.Roads[^1].Lanes.Count, Is.EqualTo(1));
            Assert.That(editor.Sentences[^1], Does.EndWith("FROM p4, p5 WITH t2"));
            hand.CheckGround();

            // Back again, one after another. Then nothing goes on from the branch any more.
            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That((hand.Roads.Count, hand.Junctions.Length, hand.Brush.Creator.AnchorNode),
                Is.EqualTo((1, 0, (INode<Vector2>)null)));
            hand.Click(0f, 50f);
            hand.Click(0f, 90f);
            Assert.That(hand.Roads[^1].Lanes.Count, Is.EqualTo(4));
            CheckSentences(editor);
        }

        // Toward where the vehicles drive it is an exit, and toward where they come from an entry.
        [Test]
        public void TheWayDecidesWhereVehiclesDrive(
            [Values(1, 2)] int count, [Values] bool isRight, [Values] bool isAhead)
        {
            var hand = new BrushHand(BrushHand.Wide);
            hand.Click(-100f, 0f);
            hand.Click(100f, 0f);
            hand.Lift();
            var road = hand.Roads[0];
            hand.Pick(road, 100f, road.Lanes.Skip(isRight ? 4 - count : 0).Take(count).ToArray());
            var place = new Vector2(isAhead ? 70f : -70f, isRight ? -60f : 60f);
            Assert.That(hand.Click(place.X, place.Y), Is.True);

            var branch = hand.Roads[^1];
            Assert.That(branch.Lanes.Count, Is.EqualTo(count));
            Assert.That(branch.Lanes.Select(branch.GetDirection), Is.All.EqualTo(isRight == isAhead ? F : B));
            var front = hand.Roads[0];
            var side = isRight ? -1f : 1f;
            CheckNear(BrushHand.GetLine(branch).From.Position, new Vector2(0f, side * (count == 1 ? 4.5f : 3f)));
            Assert.That((front, front.Rows.Count, front.Openings.Single().Lanes.Count), Is.EqualTo((road, 4, count)));
            hand.CheckGround();
        }

        // At the end of a road each lane can be picked, and what is left can be picked later.
        [Test]
        public void ARoadIsForkedAtItsEnd()
        {
            var hand = new BrushHand(BrushHand.Wide);
            hand.Click(-100f, 0f);
            hand.Click(0f, 0f);
            hand.Lift();
            var road = hand.Roads[0];
            hand.Pick(road, 100f, road.Lanes[2], road.Lanes[3]);
            CheckNear(hand.Brush.Lanes.Position, new Vector2(0f, -3f));
            Assert.That(hand.Click(70f, -30f), Is.True);
            hand.Lift();
            Assert.That(hand.Roads.Count, Is.EqualTo(2));
            hand.Pick(road, road.Spine.Length, road.Lanes[1], road.Lanes[0]);
            Assert.That(hand.Click(70f, 30f), Is.True);

            Assert.That(road.Lanes.Select(lane => BrushHand.FindNext(lane).Length), Is.EqualTo(new[] { 0, 0, 1, 1 }));
            Assert.That(hand.Roads[2].Lanes.Select(lane => BrushHand.FindNext(lane).Length), Is.All.EqualTo(1));
            Assert.That(hand.Junctions.Single().Branches.Count, Is.EqualTo(2));
            hand.CheckGround();
            CheckSentences(hand.Brush.Editor);
        }

        // It leads to a point and to the middle of another road like any other one.
        [Test]
        public void ABranchEndsAtOtherRoads()
        {
            var hand = new BrushHand(BrushHand.Wide);
            hand.Click(-100f, 0f);
            hand.Click(100f, 0f);
            hand.Lift();
            hand.Click(-100f, -80f);
            hand.Click(100f, -80f);
            hand.Lift();
            var (road, other) = (hand.Roads[0], hand.Roads[1]);

            hand.Pick(road, 50f, road.Lanes[3]);
            Assert.That(hand.Click(other, 0f, -80f), Is.True);
            hand.Lift();
            // The rest of the lane behind the first branch.
            hand.Pick(road, 110f, road.Openings.Single().Lanes.Single().Behind);
            Assert.That(hand.Click(hand.Points.Single(point => point.Position == new Vector2(100f, -80f))), Is.True);
            Assert.That(hand.Junctions.Length, Is.EqualTo(4));
            hand.CheckGround();
            CheckSentences(hand.Brush.Editor);

            // Not to the road that it leaves.
            hand.Lift();
            hand.Pick(road, 20f, road.Lanes[3]);
            Assert.That(hand.Click(road, -60f, 0f), Is.False);
        }

        [Test]
        public void PickedLanesAreLetGo()
        {
            var hand = new BrushHand(BrushHand.Wide);
            hand.Click(0f, 0f);
            hand.Click(100f, 0f);
            var road = hand.Roads[0];
            var brush = hand.Brush;

            // Drawing does not go on from the last point then.
            hand.Pick(road, 50f, road.Lanes[3]);
            Assert.That(brush.Creator.AnchorNode, Is.Null);
            Assert.That(brush.Next.Value.Template.Lanes.Count, Is.EqualTo(1));
            // No lane can leave across those that come the other way, and the pick stays.
            hand.Pick(road, 50f, road.Lanes[2]);
            Assert.That(hand.Click(90f, 50f), Is.False);
            Assert.That(brush.Lanes, Is.Not.Null);
            brush.Creator.Cancel();
            Assert.That((brush.Lanes, brush.Creator.IsCreating, brush.Next.HasValue),
                Is.EqualTo(((LanePick)null, true, false)));

            // They go with their road.
            hand.Pick(road, 50f, road.Lanes[3]);
            brush.Editor.Undo();
            Assert.That(brush.Lanes, Is.Null);
            Assert.That(hand.Click(90f, -50f), Is.True);
        }

        [Test]
        public void OnlyLanesBesideEachOtherArePicked()
        {
            var road = new Avenue(CreateLine(100f), W, B, B, F, F);
            Assert.That(new LanePick(road, 40f, road.Lanes[3], road.Lanes[2]).Lanes,
                Is.EqualTo(new[] { road.Lanes[2], road.Lanes[3] }));
            Assert.Throws<ArgumentException>(() => new LanePick(road, 40f));
            Assert.Throws<ArgumentException>(() => new LanePick(road, 40f, road.Lanes[1], road.Lanes[3]));
            Assert.Throws<ArgumentException>(() => new LanePick(road, 40f, road.Lanes[1], new Avenue(CreateLine(), W, F)
                .Lanes[0]));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LanePick(road, 101f, road.Lanes[1]));
            Assert.Throws<ArgumentNullException>(() => new LanePick(null, 0f, road.Lanes[1]));
            // Only a part of it reaches the place.
            var rest = road.Split(road.Lanes[3], 50f);
            Assert.Throws<ArgumentException>(() => new LanePick(road, 40f, rest));
            Assert.That(new LanePick(road, 60f, rest).Position, Is.EqualTo(new Vector2(60f, -4.5f)));
        }
    }
}
