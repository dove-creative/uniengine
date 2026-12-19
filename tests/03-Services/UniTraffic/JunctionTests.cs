using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.JunctionFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class JunctionTests
    {
        private const LaneDirection F = LaneDirection.Forward;
        private const LaneDirection B = LaneDirection.Backward;
        private const float W = LaneWidth;

        // Rule --------------------
        // Each link is where it comes from and where it goes, with the lanes counted from the right one for a driver.
        [TestCase("Wide", "W0S0 W0E0 W1E1 W1N1 N0W0 N0S0 N1S1 N1E1 E0N0 E0W0 E1W1 E1S1 S0E0 S0N0 S1N1 S1W1")]
        [TestCase("Crossing", "W0S0 W0E0 W1E1 W1N0 N0W0 N0S0 N0E1 E0N0 E0W0 E1W1 E1S0 S0E0 S0N0 S0W1")]
        [TestCase("Uneven", "W0S0 W0E0 W1N0 N0W0 N0S0 N0E0 E0N0 E0W0 E1S0 S0E0 S0N0 S0W0")]
        [TestCase("ThreeWay", "W0E0 W1E1 W1N0 N0W0 N0E1 E0N0 E0W0 E1W1")]
        [TestCase("Through", "W0E0 W1E1 N0W0 E0N0 E0W0 E1W1")]
        [TestCase("FiveWay", "W0D0 W0C0 W0B1 W0A0 A0W0 A0D0 A1C1 A1B1 B0A0 B1W0 B1D1 B2C1 C0B0 C0A0 C1W0 C1D1"
            + " D0C0 D0B0 D1A0 D1W0")]
        [TestCase("Zone", "W0S0 W0E0 W1N0 N0W0 N0S0 N0E0 E0N0 E0W0 E1W1 E1S0 S0E0 S0N0 S0W1")]
        public void LanesAreLinkedAsInThePicture(string picture, string links)
        {
            foreach (var isReversed in new[] { false, true })
            {
                var junction = CreateJunction(picture, out var arms, isReversed);
                Assert.That(Describe(junction, arms), Is.EquivalentTo(links.Split(' ')));

                // Nothing is linked twice.
                junction.ConnectLanes();
                Assert.That(junction.Links.Count, Is.EqualTo(links.Split(' ').Length));
            }
        }

        [TestCase(1, 3, "X0Y0")]
        [TestCase(3, 1, "X0Y0 X1Y0 X2Y0")]
        [TestCase(3, 2, "X0Y0 X1Y1 X2Y1")]
        public void ARoadCanGoOnWithAnotherNumberOfLanes(int from, int to, string links)
        {
            // The road bends a little, which is still straight ahead.
            foreach (var angle in new[] { 0f, 25f, -25f, 360f })
                Assert.That(Link((180f, from, 0), (angle, 0, to)), Is.EqualTo(links.Split(' ')), $"{angle}");
        }

        // Lanes that turn together into a road keep beside each other, from the side that they turn to.
        [TestCase(90f, 2, 3, "X0Y1 X1Y2")]
        [TestCase(-90f, 2, 3, "X0Y0 X1Y1")]
        [TestCase(90f, 3, 2, "X0Y0 X1Y0 X2Y1")]
        [TestCase(-90f, 3, 2, "X0Y0 X1Y1 X2Y1")]
        public void LanesTurnBesideEachOther(float angle, int from, int to, string links) =>
            Assert.That(Link((180f, from, 0), (angle, 0, to)), Is.EquivalentTo(links.Split(' ')));

        [TestCase(1, "X0Y0 X0Z0")]
        [TestCase(2, "X0Y0 X1Z0")]
        [TestCase(3, "X0Y0 X1Z0 X2Z0")]
        [TestCase(4, "X0Y0 X1Y0 X2Z0 X3Z0")]
        public void LanesAreDividedAmongTheRoads(int from, string links) => Assert.That(
            Link((180f, from, 0), (-90f, 0, 1), (90f, 0, 1)), Is.EquivalentTo(links.Split(' ')));

        [Test]
        public void ALaneWithNowhereToGoMergesToTheRight()
        {
            // The middle lane has neither a lane ahead nor a turn.
            Assert.That(Link((180f, 3, 0), (-90f, 0, 1), (0f, 0, 1), (90f, 0, 1)),
                Is.EquivalentTo(new[] { "X0Y0", "X0Z0", "X1Z0", "X2V0" }));
        }

        [Test]
        public void RoadsWithoutALaneThatWayAreLeftOut()
        {
            Assert.That(Link((180f, 2, 0), (90f, 2, 0)), Is.Empty);
            Assert.That(Link((180f, 0, 2), (90f, 0, 2)), Is.Empty);
            Assert.That(Link((180f, 1, 1)), Is.Empty);
        }

        // A bent road goes through where its other end is not straight ahead.
        [Test]
        public void ARoadCanGoThroughAroundABend()
        {
            var junction = new Junction();
            var arms = new[] { 180f, 60f, 10f }.Select(angle => junction.Add(CreateRoad(1, 1), RoadSide.End, angle))
                .ToArray();
            junction.Through = (arms[1], arms[0]);
            junction.ConnectLanes();

            // Only its near side is open to the third road, which is on the right for those that come from the west.
            var names = new Dictionary<char, Arm> { ['X'] = arms[0], ['Y'] = arms[1], ['Z'] = arms[2] };
            Assert.That(Describe(junction, names), Is.EquivalentTo(new[] { "X0Z0", "X0Y0", "Y0X0", "Z0Y0" }));
        }

        private static string[] Link(params (float Angle, int In, int Out)[] roads)
        {
            var junction = new Junction();
            var arms = roads.Zip("XYZV", (road, name) =>
                (name, Arm: junction.Add(CreateRoad(road.In, road.Out), RoadSide.End, road.Angle)))
                .ToDictionary(pair => pair.name, pair => pair.Arm);
            junction.ConnectLanes();

            return Describe(junction, arms);
        }

        // Links --------------------
        [Test]
        public void AnArmKnowsItsLanesFromTheRight()
        {
            var junction = new Junction();
            var road = new Road(30f, W, new Pivot(1), B, F, F, B);
            var (start, end) = (junction.Add(road, RoadSide.Start, 0f), junction.Add(road, RoadSide.End, 90f));
            var pieces = road.Rows.Select(row => row.Cells[0].Left).ToArray();

            Assert.That(end.Inbound, Is.EqualTo(new[] { pieces[2], pieces[1] }));
            Assert.That(end.Outbound, Is.EqualTo(new[] { pieces[0], pieces[3] }));
            Assert.That(start.Inbound, Is.EqualTo(new[] { pieces[0], pieces[3] }));
            Assert.That(start.Outbound, Is.EqualTo(new[] { pieces[2], pieces[1] }));
            Assert.That((end.Junction, end.Road, end.Side, end.Angle),
                Is.EqualTo((junction, road, RoadSide.End, 90f)));
        }

        [Test]
        public void LinksCanBeAddedAndRemovedByHand()
        {
            var junction = CreateJunction("Uneven", out var arms);
            // Around into the same road.
            var link = junction.Connect(arms['W'].Inbound[1], arms['W'].Outbound[0]);
            Assert.That((link.FromArm, link.ToArm), Is.EqualTo((arms['W'], arms['W'])));
            Assert.That(Describe(junction, arms).Last(), Is.EqualTo("W1W0"));

            var count = junction.Links.Count;
            junction.Disconnect(link);
            Assert.That(junction.Links.Count, Is.EqualTo(count - 1));
            Assert.Throws<ArgumentException>(() => junction.Disconnect(link));
            Assert.DoesNotThrow(() => junction.Connect(arms['W'].Inbound[1], arms['W'].Outbound[0]));

            // What was linked by hand stays when the rule is asked again, and the rest comes back.
            foreach (var each in junction.Links.Where(each => each.FromArm == arms['N']).ToArray())
                junction.Disconnect(each);
            junction.ConnectLanes();
            Assert.That(Describe(junction, arms), Does.Contain("N0E0").And.Contain("W1W0"));
            Assert.That(junction.Links.Count, Is.EqualTo(count));
        }

        [Test]
        public void OnlyLanesThatReachTheJunctionAreLinked()
        {
            var junction = new Junction();
            var (west, east) = (CreateRoad(2, 2), CreateRoad(2, 2));
            var (from, to) = (junction.Add(west, RoadSide.End, 180f), junction.Add(east, RoadSide.End, 0f));
            west.Drop(3, 10f, 2f);
            var gone = west.Rows[3].Cells[0].Left;

            // One that goes the other way, one that was dropped, its empty place, one of another road, and nothing.
            foreach (var piece in new[] { from.Outbound[0], gone, west.Rows[3].Cells[2].Left,
                CreateRoad(1, 1).Rows[1].Cells[0].Left })
                Assert.Throws<ArgumentException>(() => junction.Connect(piece, to.Outbound[0]));
            Assert.Throws<ArgumentException>(() => junction.Connect(from.Inbound[0], to.Inbound[0]));
            Assert.Throws<ArgumentNullException>(() => junction.Connect(null, to.Outbound[0]));
            Assert.Throws<ArgumentNullException>(() => junction.Connect(from.Inbound[0], null));
            Assert.Throws<ArgumentNullException>(() => junction.Disconnect(null));

            junction.Connect(from.Inbound[0], to.Outbound[0]);
            Assert.Throws<InvalidOperationException>(() => junction.Connect(from.Inbound[0], to.Outbound[0]));
            Assert.That(junction.Links.Count, Is.EqualTo(1));
        }

        [Test]
        public void RoadsAndTurnsAreChecked()
        {
            var junction = new Junction();
            var road = CreateRoad(1, 1);
            var arm = junction.Add(road, RoadSide.End, 0f);
            var other = junction.Add(road, RoadSide.Start, 90f);
            var foreign = new Junction().Add(road, RoadSide.End, 0f);

            Assert.Throws<ArgumentNullException>(() => junction.Add(null, RoadSide.End, 0f));
            Assert.Throws<ArgumentException>(() => junction.Add(road, RoadSide.End, 45f));
            Assert.Throws<ArgumentOutOfRangeException>(() => junction.Add(CreateRoad(1, 1), RoadSide.End, float.NaN));
            Assert.That(junction.Arms, Is.EqualTo(new[] { arm, other }));

            foreach (var (from, to) in new[] { (arm, arm), (arm, foreign), (foreign, arm) })
            {
                Assert.Throws<ArgumentException>(() => junction.AddGuide(from, to));
                Assert.Throws<ArgumentException>(() => junction.Through = (from, to));
            }
            Assert.Throws<ArgumentNullException>(() => junction.AddGuide(null, arm));
            Assert.Throws<ArgumentNullException>(() => junction.Through = (arm, null));
            Assert.That(junction.Through, Is.Null);

            junction.AddGuide(arm, other);
            junction.AddGuide(other, arm);
            Assert.Throws<InvalidOperationException>(() => junction.AddGuide(arm, other));
            junction.RemoveGuide(arm, other);
            Assert.That(junction.Guides, Is.EqualTo(new[] { (other, arm) }));
            Assert.Throws<ArgumentException>(() => junction.RemoveGuide(arm, other));

            junction.Through = (arm, other);
            junction.Through = null;
            Assert.That(junction.Through, Is.Null);
        }

        // Edits --------------------
        [Test]
        public void LinksStayWithTheirLanesWhenARoadIsEdited()
        {
            var junction = CreateJunction("Wide", out var arms);
            var road = arms['W'].Road;
            var before = Describe(junction, arms);

            // The ends of all lanes are other pieces now.
            var ends = arms['W'].Inbound;
            road.Cover(2, 5f, 15f, 2f);
            road.Insert(3, 6f, 14f, 1f);
            Assert.That(arms['W'].Inbound, Is.Not.EquivalentTo(ends));
            Assert.That(Describe(junction, arms), Is.EqualTo(before));

            // The outer lane goes, and the inner one is the outer one then. Vehicles still leave on both lanes.
            road.Drop(3, 20f, 2f);
            Assert.That(Describe(junction, arms),
                Is.EqualTo(before.Where(link => !link.StartsWith("W0")).Select(link => link.Replace("W1E", "W0E")
                    .Replace("W1N", "W0N"))));
            foreach (var link in junction.Links.Where(link => link.FromArm == arms['W']))
                Assert.That(arms['W'].Inbound, Does.Contain(link.From));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AZoneAtTheEndOfARoadEndsTheLinksThere(bool isReversed)
        {
            var junction = CreateJunction("Wide", out var arms, isReversed);
            var before = Describe(junction, arms);

            // The inner lane that leaves to the east.
            if (isReversed) arms['E'].Road.Cover(2, 0f, 12f, 4f);
            else arms['E'].Road.Cover(1, RoadLength - 12f, RoadLength, 4f);
            Assert.That(Describe(junction, arms), Is.EqualTo(before.Where(link => !link.EndsWith("E1"))));
            Assert.That(arms['E'].Outbound.Count, Is.EqualTo(1));
        }

        // Both ends of one road can have links of their own, also while it is a single piece.
        [Test]
        public void ARoadCanReachTwoJunctions()
        {
            var road = new Road(30f, W, new Pivot(0), F);
            var (first, second) = (new Junction(), new Junction());
            foreach (var (junction, side) in new[] { (first, RoadSide.Start), (second, RoadSide.End) })
            {
                junction.Add(road, side, side == RoadSide.Start ? 0f : 180f);
                var other = new Road(30f, W, new Pivot(0), F);
                junction.Add(other, side == RoadSide.Start ? RoadSide.End : RoadSide.Start, 90f);
                junction.ConnectLanes();
            }

            road.Cover(0, 10f, 20f, 2f);
            var (start, end) = (road.Rows[0].Cells[0].Left, road.Rows[0].Cells[4].Left);
            Assert.That((first.Links.Single().To, second.Links.Single().From), Is.EqualTo((start, end)));

            road.Cover(0, 0f, 5f, 1f);
            Assert.That((first.Links.Count, second.Links.Single().From), Is.EqualTo((0, end)));
            road.Cover(0, 25f, 30f, 1f);
            Assert.That(second.Links, Is.Empty);
        }
    }
}
