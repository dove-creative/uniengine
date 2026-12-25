using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.BrushHand;
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class BrushTests
    {
        // Drawing --------------------
        [Test]
        public void ARoadHasTheLanesOfItsTemplate()
        {
            var hand = new BrushHand(new Template(0.7f, new LaneData(-4f, B, 2.5f), new LaneData(1.5f, F, W)));
            Assert.That((hand.Click(0f, 0f), hand.Roads.Count), Is.EqualTo((true, 0)));
            Assert.That(hand.Click(40f, 0f), Is.True);

            var road = hand.Roads.Single();
            Assert.That((GetLine(road).From, GetLine(road).To), Is.EqualTo((hand.Points[0], hand.Points[1])));
            Assert.That((road.Shoulder, road.Spine.Length), Is.EqualTo((0.7f, 40f)));
            Assert.That(road.Lanes.Select(lane => (road.GetDirection(lane), lane.Width)),
                Is.EqualTo(new[] { (B, 2.5f), (F, W) }));
            CheckNear(road.Lanes[0].Start.Position, new Vector2(40f, 4f));
            CheckNear(road.Lanes[0].End.Position, new Vector2(0f, 4f));
            CheckNear(road.Lanes[1].Start.Position, new Vector2(0f, -1.5f));
            CheckNear(road.Lanes[1].End.Position, new Vector2(40f, -1.5f));
        }

        // Up to five degrees the lanes go right on into the next ones, and from there on through a Junction. The
        // farther the road turns, the more it takes: 5 m around the inner edge of the pavement.
        [TestCase(0f, 0f)]
        [TestCase(4.9f, 0f)]
        [TestCase(-5.1f, 1f)]
        [TestCase(20f, 2.116f)]
        [TestCase(-45f, 4.971f)]
        [TestCase(90f, 12f)]
        [TestCase(-90f, 12f)]
        [TestCase(120f, 17.124f)]
        [TestCase(-149f, 30.241f)]
        public void RoadsGoOnWithTheirLanes(float angle, float cut)
        {
            var hand = new BrushHand(Wide);
            hand.Click(0f, 0f);
            hand.Click(40f, 0f);
            var (sine, cosine) = MathF.SinCos(angle * MathF.PI / 180f);
            Assert.That(hand.Click(40f + 70f * cosine, 70f * sine), Is.True);
            Assert.That(hand.Click(80f + 70f * cosine, 70f * sine), Is.True);

            Assert.That((hand.Roads.Count, hand.Points.Count), Is.EqualTo((3, 4)));
            Assert.That(hand.Junctions.Length, Is.EqualTo(cut > 0f ? 2 : 0));
            var cuts = hand.Roads.Select(GetCuts).SelectMany(each => new[] { each.Start, each.End }).ToArray();
            Assert.That(cuts, Is.EqualTo(new[] { 0f, cut, cut, cut, cut, 0f }).Within(0.002f));
            for (int i = 1; i < 3; i++)
                foreach (var (before, after) in hand.Roads[i - 1].Lanes.Zip(hand.Roads[i].Lanes))
                {
                    var isForward = hand.Roads[i].GetDirection(after) == F;
                    Assert.That(FindNext(isForward ? before : after),
                        Is.EqualTo(new[] { isForward ? after : before }));
                }
            hand.CheckGround();
        }

        // The ground is as wide in a bend as on the roads, however far they turn, and all lines go on.
        [Test]
        public void ABendIsAsWideAsItsRoads([Values(30f, 60f, 90f, 127f, 149f)] float angle)
        {
            var hand = new BrushHand(Wide);
            hand.Click(-40f, 0f);
            hand.Click(0f, 0f);
            var (sine, cosine) = MathF.SinCos(angle * MathF.PI / 180f);
            hand.Click(40f * cosine, 40f * sine);
            using var designs = new DesignManager();
            foreach (var road in hand.Roads) designs.Add(road);
            designs.Add(hand.Junctions.Single());
            designs.Update();

            var tiles = designs.GetTiles();
            var across = Vector2.Normalize(new Vector2(cosine - 1f, sine));
            var width = Enumerable.Range(-4000, 8000)
                .Count(i => tiles.Look(across * i * 0.01f).Contains(RoadMaterial.Pavement)) * 0.01f;
            Assert.That(width, Is.EqualTo(14f).Within(0.1f));
            Assert.That(designs.GetDesign(hand.Junctions.Single()).Lines.Select(line => line.Material),
                Is.EquivalentTo(new[]
                {
                    RoadMaterial.White, RoadMaterial.White, RoadMaterial.Yellow,
                    RoadMaterial.WhiteDashed, RoadMaterial.WhiteDashed,
                }));
        }

        // At either end of a road, toward it and away from it.
        [Test]
        public void ARoadGoesOnAtBothEnds([Values] bool isAtEnd, [Values] bool isToward, [Values] bool isOneWay)
        {
            var hand = new BrushHand(isOneWay ? OneWay : TwoWay);
            hand.Click(0f, 0f);
            hand.Click(40f, 0f);
            hand.Lift();
            var (road, near) = (hand.Roads[0], hand.Points[isAtEnd ? 1 : 0]);
            var far = new Vector2(isAtEnd ? 70f : -30f, 5f);

            if (isToward) hand.Click(far.X, far.Y);
            else hand.Click(near);
            var isDone = isToward ? hand.Click(near) : hand.Click(far.X, far.Y);

            // Vehicles do not come from both sides to the same end of a road with a single direction.
            Assert.That(isDone, Is.EqualTo(!isOneWay || isAtEnd != isToward));
            if (!isDone) return;
            var next = hand.Roads[1];
            Assert.That(next.Lanes.Concat(road.Lanes).SelectMany(FindNext).Select(lane => lane.Avenue),
                Is.EquivalentTo(isOneWay ? new[] { isToward ? road : next } : new[] { road, next }));
            hand.CheckGround();
        }

        // The last line goes back to the first point.
        [Test]
        public void ARingOfRoadsCloses()
        {
            var hand = new BrushHand(TwoWay);
            for (int i = 0; i < 8; i++)
            {
                var (sine, cosine) = MathF.SinCos(i * MathF.PI / 4f);
                Assert.That(hand.Click(40f * cosine, 40f * sine), Is.True);
            }
            Assert.That(hand.Click(hand.Points[0]), Is.True);

            Assert.That((hand.Roads.Count, hand.Points.Count, hand.Junctions.Length), Is.EqualTo((8, 8, 8)));
            Assert.That(hand.Roads.SelectMany(road => road.Lanes),
                Is.All.Matches<Lane>(lane => FindNext(lane).Length == 1 && lane.Previous.Count == 1));
            hand.CheckGround();
        }

        // Straight on, lanes with the same place, direction and width go on, and the others end or start there.
        [Test]
        public void ANarrowerRoadGoesOnWithTheInnerLanes()
        {
            var hand = new BrushHand(Wide);
            hand.Click(0f, 0f);
            hand.Click(40f, 0f);
            hand.Brush.Template = TwoWay;
            Assert.That(hand.Click(80f, 0f), Is.True);

            var (wide, narrow) = (hand.Roads[0], hand.Roads[1]);
            Assert.That(narrow.Lanes[0].Next.Single(), Is.SameAs(wide.Lanes[1]));
            Assert.That(narrow.Lanes[1].Previous.Single(), Is.SameAs(wide.Lanes[2]));
            Assert.That(new[] { wide.Lanes[0].Previous.Count, wide.Lanes[3].Next.Count }, Is.All.Zero);
            Assert.That(hand.Junctions, Is.Empty);
            hand.CheckGround();
        }

        // Around a bend, and also straight on when no lane has its like, a Junction leads from one width to the other.
        // It is at least three times as long as an edge moves over.
        [TestCase(0f)]
        [TestCase(4f)]
        [TestCase(-30f)]
        [TestCase(90f)]
        [TestCase(-130f)]
        public void RoadsOfDifferentWidthsAreJoined(float angle)
        {
            var hand = new BrushHand(OneWay);
            hand.Click(0f, 0f);
            hand.Click(40f, 0f);
            hand.Brush.Template = Wide;
            var (sine, cosine) = MathF.SinCos(angle * MathF.PI / 180f);
            Assert.That(hand.Click(40f + 60f * cosine, 60f * sine), Is.True);

            var (narrow, wide) = (hand.Roads[0], hand.Roads[1]);
            Assert.That(FindNext(narrow.Lanes[0]), Is.EqualTo(new[] { wide.Lanes[3] }));
            var length = GetCuts(narrow).End + GetCuts(wide).Start;
            if (cosine > 0.01f) Assert.That(length, Is.GreaterThanOrEqualTo(3f * 5f * cosine - 0.01f));
            hand.CheckGround();
        }

        // Between roads that go right on, the outer lanes of the wider one bend with the others.
        [Test]
        public void AWiderRoadBendsAsAWhole()
        {
            var hand = new BrushHand(OneWay);
            hand.Click(0f, 0f);
            hand.Click(40f, 0f);
            hand.Brush.Template = new Template(1f, new[] { -9f, -6f, -3f, 0f, 3f, 6f, 9f }
                .Select(side => new LaneData(side, side < 0f ? B : F, W)).ToArray());

            Assert.That(hand.Click(100f, 5f), Is.True);
            Assert.That(hand.Junctions, Is.Empty);
            hand.CheckGround();
        }

        // Refusals --------------------
        // Neither a point nor a road is left, and another point can be taken instead.
        [TestCase(30f, 0f, TestName = "BackOverTheRoad")]
        [TestCase(10f, 15f, TestName = "TooNearToTheRoad")]
        [TestCase(43f, 3f, TestName = "TooShortForItsBend")]
        [TestCase(40.9f, 0f, TestName = "TooShort")]
        public void APointIsRefused(float x, float y)
        {
            var hand = new BrushHand(TwoWay);
            hand.Click(0f, 0f);
            hand.Click(40f, 0f);

            Assert.That(hand.Click(x, y), Is.False);
            Assert.That(hand.Brush.Creator.AnchorNode, Is.SameAs(hand.Points[1]));
            Assert.That(hand.Points[1].Segments.OfType<Segment>().Count(), Is.EqualTo(1));
            Assert.That((hand.Roads[0].Spine.Length, hand.Junctions.Length), Is.EqualTo((40f, 0)));
            Assert.That(hand.Click(40f, 10f), Is.True);
        }

        // The road that is there already has to be long enough as well.
        [Test]
        public void ABendTakesFromBothRoads()
        {
            var hand = new BrushHand(TwoWay);
            hand.Click(0f, 0f);
            Assert.That(hand.Click(9.5f, 0f), Is.True);
            Assert.That(hand.Click(9.5f, 40f), Is.False);
            Assert.That(hand.Click(40f, 10f), Is.True);
        }

        [Test]
        public void RoadsThatLeadNowhereAreNotJoined()
        {
            var hand = new BrushHand(OneWay);
            hand.Click(0f, 0f);
            hand.Click(40f, 0f);
            Assert.That(hand.Click(hand.Points[1]), Is.False);
            // The way back between the same points.
            Assert.That(hand.Click(hand.Points[0]), Is.False);

            // Vehicles would come from both sides, also when a third road does the same.
            hand.Lift();
            hand.Click(80f, 0f);
            Assert.That(hand.Click(hand.Points[1]), Is.False);
            hand.Brush.Template = new Template(1f, new LaneData(0f, B, W));
            Assert.That(hand.Click(hand.Points[1]), Is.True);
            hand.Brush.Template = OneWay;
            Assert.That(hand.Click(40f, 40f), Is.True);
            Assert.That(hand.Junctions.Single().Lanes.Count, Is.EqualTo(2));
        }

        // Dividing --------------------
        // The new road starts on the other one, or comes to it.
        [Test]
        public void ANewRoadDividesTheOneThatItMeets([Values] bool isToward, [Values] bool isReversed)
        {
            var hand = new BrushHand(Wide);
            hand.Click(isReversed ? 100f : 0f, 0f);
            hand.Click(isReversed ? 0f : 100f, 0f);
            hand.Lift();
            hand.Brush.Template = TwoWay;
            var road = hand.Roads[0];
            var (line, lanes) = (GetLine(road), road.Lanes.ToArray());

            // The point is put on the line, and splits the road at once.
            if (isToward) hand.Click(40f, 50f);
            else hand.Click(road, 40f, 2f);
            Assert.That((hand.CanDraw, hand.Roads.Count, hand.Junctions.Length),
                Is.EqualTo((true, isToward ? 1 : 2, 0)));
            Assert.That(road.Spine.Length, Is.EqualTo(isToward ? 100f : isReversed ? 60f : 40f).Within(1e-4f));
            Assert.That(isToward ? hand.Click(road, 40f, 2f) : hand.Click(40f, 50f), Is.True);
            var middle = hand.Points[isToward ? 3 : 2];
            CheckNear(middle.Position, new Vector2(40f, 0f));

            // The Avenue goes on up to there, and another one goes on behind it.
            var (rest, branch) = (hand.Roads[1], hand.Roads[2]);
            Assert.That((GetLine(road), GetLine(road).To, GetLine(rest).From, GetLine(rest).To),
                Is.EqualTo((line, middle, middle, hand.Points[1])));
            Assert.That(road.Lanes, Is.EqualTo(lanes));
            Assert.That(rest.Shoulder, Is.EqualTo(road.Shoulder));
            Assert.That(rest.Lanes.Select(lane => (rest.GetWay(lane).From.Side, rest.GetDirection(lane), lane.Width)),
                Is.EqualTo(lanes.Select(lane => (road.GetWay(lane).From.Side, road.GetDirection(lane), lane.Width))));

            // The corner begins 5 m behind the place where both edges meet.
            Assert.That(new[] { GetCuts(road), GetCuts(rest) }, Is.EqualTo(new[] { (0f, 9f), (9f, 0f) })
                .Using<(float Start, float End)>((one, other) =>
                    MathF.Abs(one.Start - other.Start) + MathF.Abs(one.End - other.End) < 0.002f));
            Assert.That(isToward ? GetCuts(branch).End : GetCuts(branch).Start, Is.EqualTo(12f).Within(0.002f));

            // Everybody can go everywhere, but not back.
            var roads = new[] { road, rest, branch };
            foreach (var from in roads)
                Assert.That(from.Lanes.SelectMany(FindNext).Select(lane => lane.Avenue).Distinct(),
                    Is.EquivalentTo(roads.Where(other => other != from)));
            Assert.That(hand.Junctions.Single().Through, Is.Null);
            hand.CheckGround();
        }

        // It does not matter how the road lies on the ground, although its halves only nearly lie in one line then.
        [Test]
        public void ARoadIsDividedAtEveryAngle()
        {
            for (int angle = 0; angle < 360; angle += 7)
            {
                var hand = new BrushHand(Wide);
                var (sine, cosine) = MathF.SinCos(angle * MathF.PI / 180f);
                var (along, left) = (new Vector2(cosine, sine), new Vector2(-sine, cosine));
                hand.Click(along.X * -43f, along.Y * -43f);
                hand.Click(along.X * 61f, along.Y * 61f);
                hand.Lift();
                hand.Brush.Template = TwoWay;
                hand.Click(left.X * 50f, left.Y * 50f);

                Assert.That(hand.Click(hand.Roads[0], 0f, 0f), Is.True, $"{angle}");
                Assert.That(new[] { GetCuts(hand.Roads[0]).End, GetCuts(hand.Roads[1]).Start },
                    Is.All.EqualTo(9f).Within(0.01f), $"{angle}");
            }
        }

        // A road goes right across the other one, from one side to the other.
        [Test]
        public void RoadsCrossEachOther()
        {
            var hand = new BrushHand(Wide);
            hand.Click(-50f, 0f);
            hand.Click(50f, 0f);
            hand.Lift();
            hand.Click(5f, 50f);
            Assert.That(hand.Click(hand.Roads[0], 5f, 0f), Is.True);
            var before = hand.Junctions.Single();
            Assert.That(hand.Click(5f, -50f), Is.True);

            // Another road is there, so there is another Junction as well.
            Assert.That((hand.Roads.Count, before.IsDisposed), Is.EqualTo((4, true)));
            Assert.That(hand.Junctions.Single().Ends.Count, Is.EqualTo(4));
            Assert.That(hand.Roads.Select(GetCuts).Select(cuts => cuts.Start + cuts.End),
                Is.All.EqualTo(12f).Within(0.002f));
            hand.CheckGround();
        }

        [Test]
        public void ARoadLiesBetweenTwoOthers()
        {
            var hand = new BrushHand(TwoWay);
            foreach (var y in new[] { 0f, 50f })
            {
                hand.Click(0f, y);
                hand.Click(100f, y);
                hand.Lift();
            }

            hand.Click(hand.Roads[0], 40f, 0f);
            Assert.That(hand.Click(hand.Roads[1], 60f, 50f), Is.True);
            Assert.That((hand.Roads.Count, hand.Points.Count, hand.Junctions.Length), Is.EqualTo((5, 6, 2)));
            Assert.That(hand.Junctions, Is.All.Matches<Junction>(junction => junction.Ends.Count == 3));
            hand.CheckGround();
        }

        // What lies behind the divided road goes on from its rest, no matter which one was drawn first.
        [Test]
        public void TheRestIsJoinedWithWhatComesNext([Values(0f, 40f)] float y, [Values] bool isNextFirst)
        {
            var hand = new BrushHand(TwoWay);
            var bends = y == 0f ? 0 : 1;
            if (!isNextFirst) hand.Click(0f, 0f);
            hand.Click(80f, 0f);
            hand.Click(120f, y);
            hand.Lift();
            if (isNextFirst)
            {
                hand.Click(0f, 0f);
                hand.Click(hand.Points[0]);
                hand.Lift();
            }
            Assert.That(hand.Junctions.Length, Is.EqualTo(bends));

            var (road, next) = (hand.Roads[isNextFirst ? 1 : 0], hand.Roads[isNextFirst ? 0 : 1]);
            hand.Click(40f, -40f);
            Assert.That(hand.Click(road, 40f, 0f), Is.True);
            var rest = hand.Roads[2];
            Assert.That(FindNext(rest.Lanes[1]), Is.EqualTo(new[] { next.Lanes[1] }));
            Assert.That(FindNext(next.Lanes[0]), Is.EqualTo(new[] { rest.Lanes[0] }));
            Assert.That(hand.Junctions.Length, Is.EqualTo(bends + 1));
            hand.CheckGround();
        }

        // Another road also comes to a point at which some roads meet already.
        [Test]
        public void AThirdRoadComesToABend()
        {
            var hand = new BrushHand(TwoWay);
            foreach (var place in new[] { new Vector2(-40f, 0f), new Vector2(0f, 0f), new Vector2(30f, 30f) })
                hand.Click(place.X, place.Y);
            hand.Lift();
            hand.Click(10f, -40f);
            Assert.That(hand.Click(hand.Points[1]), Is.True);

            Assert.That(hand.Junctions.Single().Ends.Count, Is.EqualTo(3));
            hand.CheckGround();
        }

        [Test]
        public void ARoadIsNotDividedWhereNothingFits()
        {
            var hand = new BrushHand(TwoWay);
            hand.Click(0f, 0f);
            hand.Click(100f, 0f);
            hand.Lift();
            var road = hand.Roads[0];

            // Too near to an end: the corner takes 9 m, and one more has to be left.
            hand.Click(9.5f, 50f);
            Assert.That(hand.Click(road, 9.5f, 0f), Is.False);
            hand.Lift();
            // Too near to the road itself, and along it.
            hand.Click(100f, 30f);
            Assert.That(hand.Click(road, 40f, 0f), Is.False);
            hand.Lift();
            hand.Click(hand.Points[0]);
            Assert.That(hand.Click(road, 70f, 0f), Is.False);
            Assert.That(hand.Click(hand.Points[1]), Is.False);
            hand.Lift();
            // The first point as well, when nothing would be left on one side of it.
            Assert.That(hand.Click(road, 0.5f, 0f), Is.False);
            Assert.That((hand.Roads.Count, road.Spine.Length, hand.Junctions.Length), Is.EqualTo((1, 100f, 0)));

            // Lanes that were changed by hand do not go through as a whole.
            road.Split(road.Lanes[1], 50f);
            Assert.That(hand.Click(road, 40f, 0f), Is.False);
            hand.Click(40f, 50f);
            Assert.That(hand.Click(road, 40f, 0f), Is.False);
            Assert.That(hand.Click(40f, 80f), Is.True);
        }

        // Someone else has connected the lanes at the end of the road.
        [Test]
        public void ForeignConnectionsAreLeftAlone()
        {
            var hand = new BrushHand(TwoWay);
            hand.Click(0f, 0f);
            hand.Click(100f, 0f);
            hand.Lift();
            var other = new Avenue(CreateLine(new Vector2(110f, 0f), new Vector2(150f, 0f)), W, B, F);
            var junction = new Junction();
            junction.ConnectLanes(hand.Roads[0].GetEnd(SpineSide.End), other.GetEnd(SpineSide.Start));

            hand.Click(hand.Points[1]);
            Assert.That(hand.CanDraw, Is.False);
            Assert.That(hand.Click(100f, 50f), Is.False);
            hand.Lift();
            hand.Click(40f, 50f);
            Assert.That(hand.Click(hand.Roads[0], 40f, 0f), Is.False);
            Assert.That(junction.Lanes.Count, Is.EqualTo(2));
        }

        // The new point belongs to both halves before anything is drawn from it, and vehicles do not notice it.
        [Test]
        public void ASplitRoadGoesRightOn()
        {
            var hand = new BrushHand(Wide);
            hand.Click(0f, 0f);
            hand.Click(100f, 0f);
            hand.Lift();
            Assert.That(hand.Click(hand.Roads[0], 40f, 3f), Is.True);
            hand.Lift();

            var (front, back) = (hand.Roads[0], hand.Roads[1]);
            foreach (var (one, other) in front.Lanes.Zip(back.Lanes))
                Assert.That(front.GetDirection(one) == F ? one.Next : one.Previous, Is.EqualTo(new[] { other }));
            Assert.That(hand.Brush.Editor.TryMove(hand.Points[2], new Vector2(40f, 20f)), Is.True);
            Assert.That(hand.Junctions.Length, Is.EqualTo(1));
            hand.CheckGround();
        }

        // Edit --------------------
        [Test]
        public void APointMovesWithItsRoads()
        {
            var hand = new BrushHand(TwoWay);
            foreach (var x in new[] { 0f, 40f, 80f, 120f }) hand.Click(x, 0f);
            var lanes = hand.Roads.SelectMany(road => road.Lanes).ToArray();

            // Both roads at the point turn now, and so do those at the next one.
            Assert.That(hand.Brush.Editor.TryMove(hand.Points[1], new Vector2(42f, 8f)), Is.True);
            Assert.That(hand.Points[1].Position, Is.EqualTo(new Vector2(42f, 8f)));
            Assert.That(hand.Junctions.Length, Is.EqualTo(2));
            hand.CheckGround();
            var junctions = hand.Junctions;
            Assert.That(hand.Brush.Editor.TryMove(hand.Points[1], new Vector2(42f, 12f)), Is.True);
            Assert.That(hand.Junctions, Is.EqualTo(junctions));
            Assert.That(GetCuts(hand.Roads[0]).End, Is.GreaterThan(1f));
            hand.CheckGround();

            // The roads are too near to each other here, and too short on both sides.
            foreach (var place in new[] { new Vector2(40f, 160f), new Vector2(80f, 0f), new Vector2(0f, 0.5f) })
                Assert.That(hand.Brush.Editor.TryMove(hand.Points[1], place), Is.False, $"{place}");
            Assert.That(hand.Points[1].Position, Is.EqualTo(new Vector2(42f, 12f)));

            // In one line they go right on again. The lanes are the same all the time.
            Assert.That(hand.Brush.Editor.TryMove(hand.Points[1], new Vector2(40f, 0f)), Is.True);
            Assert.That(hand.Junctions, Is.Empty);
            Assert.That(hand.Roads.Select(road => road.Spine.Length), Is.All.EqualTo(40f));
            Assert.That(hand.Roads.SelectMany(road => road.Lanes), Is.EqualTo(lanes));
            Assert.That(hand.Roads[1].Lanes[1].Previous.Single(), Is.SameAs(hand.Roads[0].Lanes[1]));
            hand.CheckGround();

            Assert.Throws<ArgumentException>(() => hand.Brush.Editor.TryMove(new Node(), Vector2.One));
            Assert.Throws<ArgumentNullException>(() => hand.Brush.Editor.TryMove(null, Vector2.One));
        }

        // The rule for the lanes counts the angles, so other lanes are connected afterwards.
        [Test]
        public void LanesAreConnectedAgainWhereMoreRoadsMeet()
        {
            var hand = new BrushHand(Wide);
            hand.Click(-60f, 0f);
            hand.Click(60f, 0f);
            hand.Lift();
            hand.Click(0f, 60f);
            hand.Click(hand.Roads[0], 0f, 0f);
            var (west, east, junction) = (hand.Roads[0], hand.Roads[1], hand.Junctions.Single());
            Assert.That(west.Lanes[3].Next.Count, Is.EqualTo(1));

            Assert.That(hand.Brush.Editor.TryMove(hand.Points[1], new Vector2(45f, -60f)), Is.True);
            Assert.That(hand.Junctions, Is.EqualTo(new[] { junction }));
            var fresh = new Junction();
            var ends = new[]
            {
                west.GetEnd(SpineSide.End), east.GetEnd(SpineSide.Start), hand.Roads[2].GetEnd(SpineSide.End),
            };
            fresh.ConnectLanes(ends);
            Assert.That(junction.Lanes.Select(lane => (lane.Start, lane.End)),
                Is.EquivalentTo(fresh.Lanes.Select(lane => (lane.Start, lane.End))));
            fresh.Dispose();
            hand.CheckGround();
        }

        // The other road goes up to the point again, also when the line of the erased one is still there.
        [Test]
        public void AnErasedRoadLeavesItsEndsFree([Values] bool keepsLine, [Values] bool isBent)
        {
            var hand = new BrushHand(TwoWay);
            foreach (var x in new[] { 0f, 40f, 80f }) hand.Click(x, isBent && x == 80f ? 40f : 0f);
            hand.Lift();
            Assert.That(hand.Junctions.Length, Is.EqualTo(isBent ? 1 : 0));
            hand.Erase(hand.Roads[0], keepsLine);
            Assert.That((hand.Junctions.Length, hand.Roads[0].Spine.Length),
                Is.EqualTo((0, isBent ? 40f * MathF.Sqrt(2f) : 40f)).Within(1e-4f));

            Assert.That(hand.Click(0f, 10f), Is.True);
            Assert.That(hand.Click(hand.Points[1]), Is.True);
            Assert.That(FindNext(hand.Roads[1].Lanes[1]), Is.EqualTo(new[] { hand.Roads[0].Lanes[1] }));
            hand.CheckGround();
        }

        // Without the road for which it was divided, both halves go right on into each other.
        [Test]
        public void ADividedRoadGoesOnWithoutTheOther()
        {
            var hand = new BrushHand(Wide);
            hand.Click(0f, 0f);
            hand.Click(100f, 0f);
            hand.Lift();
            hand.Click(40f, 50f);
            hand.Click(hand.Roads[0], 40f, 0f);
            hand.Erase(hand.Roads[2]);

            Assert.That(hand.Junctions, Is.Empty);
            Assert.That(hand.Roads.Select(road => road.Spine.Length), Is.EqualTo(new[] { 40f, 60f }));
            Assert.That(hand.Roads[0].Lanes.Zip(hand.Roads[1].Lanes), Is.All.Matches<(Lane One, Lane Other)>(pair =>
                pair.One.Next.Concat(pair.One.Previous).Single() == pair.Other));
            hand.CheckGround();
        }

        // Two roads are left that turn by more than a right angle. They can still be used.
        [Test]
        public void WhatIsLeftOfACrossingStaysUsable()
        {
            var hand = new BrushHand(TwoWay);
            hand.Click(-60f, 0f);
            hand.Click(60f, 0f);
            hand.Lift();
            hand.Click(40f, 60f);
            hand.Click(hand.Roads[0], 0f, 0f);
            hand.Lift();
            hand.Erase(hand.Roads[0]);

            Assert.That(hand.Junctions.Single().Ends.Count, Is.EqualTo(2));
            Assert.That(hand.Roads.SelectMany(road => road.Lanes).Count(lane => FindNext(lane).Length == 1),
                Is.EqualTo(2));
            hand.CheckGround();
            hand.Click(hand.Points[1]);
            Assert.That(hand.Click(100f, 0f), Is.True);
            hand.Lift();
            hand.Click(-60f, 0f);
            Assert.That(hand.Click((Node)GetLine(hand.Roads[0]).From), Is.True);
            hand.CheckGround();
        }

        // Setup --------------------
        [Test]
        public void ATemplateIsAlwaysARoad()
        {
            Assert.Throws<ArgumentException>(() => new Template(0f));
            Assert.Throws<ArgumentNullException>(() => new Template(0f, null));
            foreach (var shoulder in new[] { -1f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => new Template(shoulder, new LaneData(0f, F, W)));
            foreach (var lane in new[]
            {
                default, new LaneData(0f, F, -1f), new LaneData(0f, F, float.NaN), new LaneData(float.NaN, F, W),
                new LaneData(float.PositiveInfinity, F, W), new LaneData(2.9f, F, W),
            })
                Assert.Throws<ArgumentException>(() => new Template(0f, new LaneData(0f, F, W), lane));

            // It does not change with the array that it was made from.
            var lanes = new[] { new LaneData(0f, F, W) };
            var template = new Template(0f, lanes);
            lanes[0] = default;
            Assert.That(template.Lanes[0].Width, Is.EqualTo(W));
        }

        // They also stay joined, and are joined again when one of them ends.
        [Test]
        public void TheRoadsStayWhenTheBrushEnds()
        {
            var hand = new BrushHand(TwoWay);
            Assert.Throws<ArgumentNullException>(() => new Brush(null, () => default));
            Assert.Throws<ArgumentNullException>(() => new Brush(TwoWay, null));
            Assert.Throws<ArgumentNullException>(() => hand.Brush.Template = null);
            foreach (var place in new[] { new Vector2(0f, 0f), new Vector2(40f, 0f), new Vector2(40f, 40f) })
                hand.Click(place.X, place.Y);
            hand.Brush.Dispose();

            Assert.That((hand.Brush.Creator.IsDisposed, hand.Brush.CanDraw), Is.EqualTo((true, false)));
            Assert.That((hand.Roads[0].IsDisposed, hand.Roads[0].Lanes.Count, hand.Junctions.Length),
                Is.EqualTo((false, 2, 1)));
            hand.Erase(hand.Roads[1]);
            Assert.That((hand.Roads[0].Spine.Length, hand.Junctions.Length), Is.EqualTo((40f, 0)));
        }
    }
}
