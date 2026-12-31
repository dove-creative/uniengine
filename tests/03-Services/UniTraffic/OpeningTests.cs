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
    // Roads that come to some lanes of another one, which goes on beside the Junction there as a single road.
    [TestFixture, Category("UniTraffic")]
    public class OpeningTests
    {
        private const string Templates = "DEFINE template out AS (0f) WIDTH 3 SHOULDER 1\n"
            + "DEFINE template into AS (0b) WIDTH 3 SHOULDER 1\nDEFINE template right AS (-1.5f, 1.5f) WIDTH 3 SHOULDER 1\n";
        private const string Straight = "DEFINE road a FROM (-100, 0), (100, 0) WITH four\n" + Templates;
        // It turns to the right.
        private const string Curve = "DEFINE road a FROM (-70, 40), (0, 0) WITH four, quadratic((0.8, 37.6))\n" + Templates;

        private static Avenue Find(TdlEditor editor, string name) => editor.FindRoads(name).Single();
        private static string Write(Vector2 place) => FormattableString.Invariant($"({place.X:0.###}, {place.Y:0.###})");
        private static void CheckGround(TdlEditor editor) =>
            BrushHand.CheckGround(editor.Roads.ToArray(), editor.Junctions.ToArray());
        private static Vector2 Turn(Vector2 way, float angle) =>
            Vector2.Transform(way, Matrix3x2.CreateRotation(angle * MathF.PI / 180f));

        // Draws a road from a place beside the other one, turned away from its direction to the right or to the left.
        private static Avenue Draw(TdlEditor editor, float along, float side, float angle, float length, string kind)
        {
            var road = Find(editor, "a");
            var start = along - Vector2.Distance(BrushHand.GetLine(road).From.Position, road.Spine.GetPosition((0f, 0f)));
            var place = road.Spine.GetPosition((start, side)) + Turn(road.Spine.GetDirection(start), angle) * length;
            editor.Run(FormattableString.Invariant($"DEFINE point q ON a AT {along} SIDE {side}\n")
                + $"DEFINE road d FROM q, {Write(place)} WITH {kind}");
            return Find(editor, "d");
        }

        private static int CountStraight(TdlEditor editor) => editor.Junctions.Single().Lanes
            .Count(lane => lane.Previous[0].Avenue == lane.Next[0].Avenue);


        // Angles --------------------
        [Test]
        public void ARampLeavesWithoutASplit(
            [Values(5f, 10f, 20f, 30f, 45f, 70f, 90f)] float angle, [Values(1, 2)] int count, [Values] bool isRight)
        {
            using var editor = CreateEditor(Straight);
            var road = Find(editor, "a");
            var sign = isRight ? 1f : -1f;
            var ramp = Draw(editor, 100f, (count == 1 ? 4.5f : 1.5f) * sign, (isRight ? -1f : 1f) * angle, 120f,
                isRight ? "out" : "into");

            Assert.That((editor.Roads.Count, Find(editor, "a")), Is.EqualTo((2, road)));
            var opening = road.Openings.Single();
            Assert.That((opening.IsRight, opening.Lanes.Count, road.Rows.Count, road.Lanes.Count),
                Is.EqualTo((isRight, count, 4, 4 + count)));
            Assert.That(CountStraight(editor), Is.EqualTo(count));
            foreach (var (before, behind) in opening.Lanes)
                Assert.That(isRight ? BrushHand.FindNext(before) : ramp.Lanes[0].Next.SelectMany(lane => lane.Next),
                    isRight ? Is.EquivalentTo(new[] { behind, ramp.Lanes[0] }) : Does.Contain(behind));
            CheckGround(editor);
            CheckSentences(editor);
        }

        // Where the road turns away from it, the ramp gets out soon even when it leaves straight on.
        [Test]
        public void ARampGoesStraightOnFromACurve([Values(0f, 2f, 5f, 12f, 20f, 40f)] float angle)
        {
            using var editor = CreateEditor(Curve);
            Draw(editor, 65f, -4.5f, angle, 38f, "into");
            var opening = Find(editor, "a").Openings.Single();
            Assert.That(opening.To - opening.From, Is.LessThan(30f));
            Assert.That(editor.Junctions.Single().Lanes.Count, Is.EqualTo(2));
            CheckGround(editor);
            CheckSentences(editor);
        }

        // Without a way out it is drawn all the same, but nobody goes there.
        [TestCase(0f, 60f), TestCase(2f, 60f), TestCase(5f, 40f), TestCase(12f, 15f)]
        public void ARampThatStaysOnTheRoadIsNotJoined(float angle, float length)
        {
            using var editor = CreateEditor(Straight);
            Draw(editor, 100f, 4.5f, -angle, length, "out");
            Assert.That((editor.Roads.Count, editor.Junctions.Count, Find(editor, "a").Openings.Count),
                Is.EqualTo((2, 0, 0)));
            CheckSentences(editor);
        }

        // Edit --------------------
        private const string Ramps = Straight + "DEFINE point q ON a AT 60 SIDE 4.5 DEFINE road d FROM q, (20, -50) WITH out\n"
            + "DEFINE point s ON a AT 130 SIDE 1.5 DEFINE road e FROM s, (80, -40) WITH out\n"
            + "DEFINE point u ON a AT 70 SIDE -4.5 DEFINE road f FROM u, (-60, 50) WITH out";

        // The Junctions are the same ones as long as the same lanes go on into each other.
        [Test]
        public void TheRoadMovesWithItsRamps()
        {
            using var editor = CreateEditor(Ramps);
            var (road, junctions, lanes) = (Find(editor, "a"), editor.Junctions, Find(editor, "a").Lanes.ToArray());
            Assert.That((road.Openings.Count, junctions.Count), Is.EqualTo((3, 3)));
            CheckGround(editor);
            var before = Describe(editor);
            foreach (var place in new[] { new Vector2(-105f, 12f), new Vector2(-90f, -8f), new Vector2(-101f, 0f) })
            {
                Assert.That(editor.TryMove((Node)editor.Find("p1").Single(), place), Is.True, $"{place}");
                Assert.That((editor.Junctions, road.Lanes), Is.EqualTo((junctions, (IReadOnlyList<Lane>)lanes)));
                CheckGround(editor);
            }
            // One of them would have no place any more.
            Assert.That(editor.TryMove((Node)editor.Find("p1").Single(), new Vector2(60f, 0f)), Is.False);
            editor.TryMove((Node)editor.Find("p1").Single(), new Vector2(-100f, 0f));
            Assert.That(Describe(editor), Is.EqualTo(before));

            editor.Run("APPLY quadratic((0, 30)) TO a");
            Assert.That(road.Openings.Count, Is.EqualTo(3));
            CheckGround(editor);
            editor.Run("MOVE a BY (5, 5)");
            CheckGround(editor);
            CheckSentences(editor);
            editor.Undo();
            editor.Undo();
            Assert.That(Describe(editor), Is.EqualTo(before));
        }

        [TestCase("DROP d", 2), TestCase("DROP d, e, f", 0), TestCase("SINGLE DROP a", 0), TestCase("DROP a", 0)]
        [TestCase("SINGLE DROP q", 2)]
        [TestCase("DEFINE point c ON a AT 100 SPLIT a AT c INTO a, b", 3)]
        [TestCase("DEFINE template five AS (-4.5b, -1.5b, 1.5f, 4.5f, 7.5f) WIDTH 3 SHOULDER 2 APPLY five TO a", 3)]
        [TestCase("DEFINE road g FROM p2, (100, 60) WITH two", 4)]
        [TestCase("DEFINE point c ON a AT 100 SPLIT a AT c INTO a, b DEFINE road g FROM c, (0, 60) WITH two", 4)]
        [TestCase("DEFINE point h ON d AT 35 SIDE 0 DEFINE road g FROM h, (40, -30) WITH out", 4)]
        public void SomethingIsChanged(string text, int junctions)
        {
            using var editor = CreateEditor(Ramps);
            var before = Describe(editor);
            editor.Run(text);
            Assert.That(editor.Junctions.Count, Is.EqualTo(junctions));
            Assert.That(editor.Roads.All(road => road.Rows.Count == road.Lanes.Count
                - road.Openings.Sum(opening => opening.Lanes.Count)), Is.True);
            if (editor.Roads.Count > 0) CheckGround(editor);
            CheckSentences(editor);
            editor.Undo();
            Assert.That(Describe(editor), Is.EqualTo(before));
            CheckGround(editor);
        }

        [Test]
        public void TwoRampsOnOneLaneNeedRoom([Values(1f, 8f, 25f, 40f)] float gap)
        {
            using var editor = CreateEditor(Straight + "DEFINE point q ON a AT 100 SIDE 4.5\n"
                + "DEFINE road d FROM q, (40, -40) WITH out");
            var before = Describe(editor);
            var text = FormattableString.Invariant($"DEFINE point s ON a AT {100f + gap} SIDE 4.5\n")
                + FormattableString.Invariant($"DEFINE road e FROM s, ({40f + gap}, -40) WITH out");
            if (gap >= 25f) editor.Run(text);
            else Assert.That(Assert.Throws<GdlException>(() => editor.Run(text)).Message, Does.Contain("no room"));
            Assert.That(editor.Junctions.Count, Is.EqualTo(gap >= 25f ? 2 : 1));
            if (gap < 25f) Assert.That(Describe(editor), Is.EqualTo(before));
            CheckGround(editor);
        }

        // From one place they go on through one Junction, as long as they do not cross each other.
        [Test]
        public void TwoRampsLeaveFromOnePlace()
        {
            using var editor = CreateEditor(Straight + "DEFINE point q ON a AT 100 SIDE 4.5\n"
                + "DEFINE road d FROM q, (60, -40) WITH out DEFINE road e FROM q, (20, -60) WITH out");
            Assert.That((editor.Junctions.Single().Ends.Count, editor.Junctions.Single().Lanes.Count), Is.EqualTo((4, 3)));
            CheckGround(editor);
            Assert.That(Assert.Throws<GdlException>(() => editor.Run("DEFINE road g FROM q, (-60, -40) WITH into")).Message,
                Does.Contain("across other lanes"));
        }

        // Points --------------------
        // Any angle can be drawn. Nobody turns by more than 150 degrees, and two such roads only end beside each other.
        [Test]
        public void ARoadIsDrawnAtAnyAngle(
            [Values(0f, 3f, 12f, 20f, 29f, 31f, 60f, 120f, 168f, 180f)] float angle, [Values] bool isThird)
        {
            using var editor = CreateEditor("DEFINE road a FROM (-100, 0), (0, 0) WITH two");
            if (isThird) editor.Run("DEFINE road b FROM p2, (100, 0) WITH two");
            // From the way back over the first road, or over the second one.
            var end = Turn(isThird ? Vector2.UnitX : -Vector2.UnitX, angle) * 110f;
            editor.Run($"DEFINE road c FROM p2, {Write(end)} WITH two");
            Assert.That(editor.Roads.Count, Is.EqualTo(isThird ? 3 : 2));

            var isApart = isThird ? angle is < 8f or > 172f : angle < 30f;
            var isStraight = !isThird && angle == 180f;
            Assert.That(editor.Junctions.Count, Is.EqualTo(isApart || isStraight ? 0 : 1));
            var c = Find(editor, "c");
            foreach (var from in editor.Roads)
                foreach (var to in editor.Roads.Where(road => road != from))
                {
                    var turn = MathF.Abs(MathF.IEEERemainder(GetAngle(to) - GetAngle(from) + 180f, 360f));
                    var goes = from.Lanes.SelectMany(BrushHand.FindNext).Any(to.Lanes.Contains);
                    var isOut = isApart && (from == c || to == c);
                    Assert.That(goes, Is.EqualTo(turn < 150f && !isOut), $"{turn}");
                }
            if (!isApart) CheckGround(editor);
            CheckSentences(editor);

            float GetAngle(Avenue road) => road.GetEnd(BrushHand.GetLine(road).From.Position == Vector2.Zero
                ? SpineSide.Start : SpineSide.End).Angle;
        }
    }
}
