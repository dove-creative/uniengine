using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using static BlackThunder.UniEngine.Tests.JunctionFixture;
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class JunctionTests
    {
        // Rule --------------------
        // Each lane is where it comes from and where it goes, with the lanes counted from the right one for a driver.
        [TestCase("Wide", "W0S0 W0E0 W1E1 W1N1 N0W0 N0S0 N1S1 N1E1 E0N0 E0W0 E1W1 E1S1 S0E0 S0N0 S1N1 S1W1")]
        [TestCase("Crossing", "W0S0 W0E0 W1E1 W1N0 N0W0 N0S0 N0E1 E0N0 E0W0 E1W1 E1S0 S0E0 S0N0 S0W1")]
        [TestCase("Uneven", "W0S0 W0E0 W1N0 N0W0 N0S0 N0E0 E0N0 E0W0 E1S0 S0E0 S0N0 S0W0")]
        [TestCase("ThreeWay", "W0E0 W1E1 W1N0 N0W0 N0E1 E0N0 E0W0 E1W1")]
        [TestCase("Through", "W0E0 W1E1 N0W0 E0N0 E0W0 E1W1")]
        [TestCase("FiveWay", "W0D0 W0C0 W0B1 W0A0 A0W0 A0D0 A1C1 A1B1 B0A0 B1W0 B1D1 B2C1 C0B0 C0A0 C1W0 C1D1"
            + " D0C0 D0B0 D1A0 D1W0")]
        [TestCase("Zone", "W0S0 W0E0 W1N0 N0W0 N0S0 N0E0 E0N0 E0W0 E1W1 E1S0 S0E0 S0N0 S0W1")]
        public void LanesAreConnectedAsInThePicture(string picture, string lanes)
        {
            foreach (var isReversed in new[] { false, true })
            {
                var junction = CreateJunction(picture, out var ends, isReversed);
                Assert.That(Describe(junction, ends), Is.EquivalentTo(lanes.Split(' ')));
                Assert.That(junction.Ends, Is.EquivalentTo(ends.Values));

                // Nothing is connected twice.
                junction.ConnectLanes(ends.Values.ToArray());
                Assert.That(junction.Lanes.Count, Is.EqualTo(lanes.Split(' ').Length));
            }
        }

        [TestCase(1, 3, "X0Y0")]
        [TestCase(3, 1, "X0Y0 X1Y0 X2Y0")]
        [TestCase(3, 2, "X0Y0 X1Y1 X2Y1")]
        public void ARoadCanGoOnWithAnotherNumberOfLanes(int from, int to, string lanes)
        {
            // The road bends a little, which is still straight ahead.
            foreach (var angle in new[] { 0f, 25f, -25f, 360f })
                Assert.That(Connect((180f, from, 0), (angle, 0, to)), Is.EqualTo(lanes.Split(' ')), $"{angle}");
        }

        // Lanes that turn together into a road keep beside each other, from the side that they turn to.
        [TestCase(90f, 2, 3, "X0Y1 X1Y2")]
        [TestCase(-90f, 2, 3, "X0Y0 X1Y1")]
        [TestCase(90f, 3, 2, "X0Y0 X1Y0 X2Y1")]
        [TestCase(-90f, 3, 2, "X0Y0 X1Y1 X2Y1")]
        public void LanesTurnBesideEachOther(float angle, int from, int to, string lanes) =>
            Assert.That(Connect((180f, from, 0), (angle, 0, to)), Is.EquivalentTo(lanes.Split(' ')));

        [TestCase(1, "X0Y0 X0Z0")]
        [TestCase(2, "X0Y0 X1Z0")]
        [TestCase(3, "X0Y0 X1Z0 X2Z0")]
        [TestCase(4, "X0Y0 X1Y0 X2Z0 X3Z0")]
        public void LanesAreDividedAmongTheRoads(int from, string lanes) => Assert.That(
            Connect((180f, from, 0), (-90f, 0, 1), (90f, 0, 1)), Is.EquivalentTo(lanes.Split(' ')));

        [Test]
        public void ALaneWithNowhereToGoMergesToTheRight()
        {
            // The middle lane has neither a lane ahead nor a turn.
            Assert.That(Connect((180f, 3, 0), (-90f, 0, 1), (0f, 0, 1), (90f, 0, 1)),
                Is.EquivalentTo(new[] { "X0Y0", "X0Z0", "X1Z0", "X2V0" }));
        }

        [Test]
        public void RoadsWithoutALaneThatWayAreLeftOut()
        {
            Assert.That(Connect((180f, 2, 0), (90f, 2, 0)), Is.Empty);
            Assert.That(Connect((180f, 0, 2), (90f, 0, 2)), Is.Empty);
            Assert.That(Connect((180f, 1, 1)), Is.Empty);
        }

        // A bent road goes through where its other end is not straight ahead.
        [Test]
        public void ARoadCanGoThroughAroundABend()
        {
            var places = CreatePlaces((180f, 1, 1), (60f, 1, 1), (10f, 1, 1));
            var junction = CreateJunction(places, out var ends, ('Y', 'X'));

            // Only its near side is open to the third road, which is on the right for those that come from the west.
            Assert.That(Describe(junction, ends), Is.EquivalentTo(new[] { "X0Z0", "X0Y0", "Y0X0", "Z0Y0" }));
        }

        // Two lanes of one road that has split before the junction do not lead back into each other.
        [Test]
        public void NobodyTurnsBackIntoTheOtherBranchOfARoad() => Assert.That(
            Connect((180f, 1, 0), (200f, 0, 1), (0f, 1, 1)), Is.EquivalentTo(new[] { "X0Z0", "Z0Y0" }));

        private static string[] Connect(params (float Angle, int In, int Out)[] roads) =>
            Describe(CreateJunction(CreatePlaces(roads), out var ends), ends);

        private static Place[] CreatePlaces(params (float Angle, int In, int Out)[] roads) =>
            roads.Zip("XYZV", (road, name) => new Place
            {
                Name = name, Angle = road.Angle, In = road.In, Out = road.Out,
            }).ToArray();

        // Lanes --------------------
        [Test]
        public void ALaneOfTheJunctionJoinsBothLanes()
        {
            foreach (var picture in Pictures.Keys)
            {
                var junction = CreateJunction(picture, out var ends);
                foreach (var lane in junction.Lanes)
                {
                    Assert.That((lane.Junction, lane.Avenue), Is.EqualTo((junction, (Avenue)null)));
                    Assert.That((lane.Previous.Single().End, lane.Next.Single().Start),
                        Is.EqualTo((lane.Start, lane.End)));
                    Assert.That(lane.Previous.Single().Next, Does.Contain(lane));

                    // It leaves and arrives in the directions of the roads.
                    var hinges = lane.Path.Hinges;
                    var (from, to) = (lane.Previous.Single().Path.Hinges, lane.Next.Single().Path.Hinges);
                    CheckWay(hinges[1].Position - hinges[0].Position, from[^1].Position - from[^2].Position);
                    CheckWay(hinges[^1].Position - hinges[^2].Position, to[1].Position - to[0].Position);
                }
            }

            static void CheckWay(Vector2 way, Vector2 other) => Assert.That(
                Vector2.Dot(Vector2.Normalize(way), Vector2.Normalize(other)), Is.GreaterThan(0.99f));
        }

        [Test]
        public void LanesCanBeAddedAndRemovedByHand()
        {
            var junction = CreateJunction("Uneven", out var ends);
            // Around into the same road.
            var lane = junction.AddLane(ends['W'].Inbound[1], ends['W'].Outbound[0]);
            Assert.That(Describe(junction, ends).Last(), Is.EqualTo("W1W0"));

            var count = junction.Lanes.Count;
            junction.RemoveLane(lane);
            Assert.That((junction.Lanes.Count, lane.Path.IsDisposed), Is.EqualTo((count - 1, true)));
            Assert.Throws<ArgumentException>(() => junction.RemoveLane(lane));
            Assert.DoesNotThrow(() => junction.AddLane(ends['W'].Inbound[1], ends['W'].Outbound[0]));

            // What was connected by hand stays when the rule is asked again, and the rest comes back.
            foreach (var each in ends['N'].Inbound[0].Next) junction.RemoveLane(each);
            junction.ConnectLanes(ends.Values.ToArray());
            Assert.That(Describe(junction, ends), Does.Contain("N0E0").And.Contain("W1W0"));
            Assert.That(junction.Lanes.Count, Is.EqualTo(count));
        }

        [Test]
        public void OnlyLanesThatReachTheJunctionAreConnected()
        {
            var places = CreatePlaces((180f, 2, 2), (0f, 2, 2));
            var (west, east) = (CreateRoad(places[0]), CreateRoad(places[1]));
            var (from, to) = (GetEnd(places[0], west), GetEnd(places[1], east));
            var gone = west.Split(west.Lanes[0], 15f);
            west.RemoveLane(gone);
            var ended = west.Lanes[0];
            var starting = to.Outbound[1];
            var end = new Node(starting.Start.Position - new Vector2(30f, 0f));
            var next = new Avenue(new Segment(end, starting.Start));
            next.Continue(starting);
            var junction = new Junction();

            // One that was removed, one that ends before, one that comes from another Avenue, and nothing.
            foreach (var lane in new[] { gone, ended })
                Assert.Throws<ArgumentException>(() => junction.AddLane(lane, to.Outbound[0]));
            foreach (var lane in new[] { gone, starting })
                Assert.Throws<ArgumentException>(() => junction.AddLane(from.Inbound[0], lane));
            Assert.Throws<ArgumentNullException>(() => junction.AddLane(null, to.Outbound[0]));
            Assert.Throws<ArgumentNullException>(() => junction.AddLane(from.Inbound[0], null));
            Assert.Throws<ArgumentNullException>(() => junction.RemoveLane(null));

            var added = junction.AddLane(from.Inbound[0], to.Outbound[0]);
            Assert.Throws<InvalidOperationException>(() => junction.AddLane(from.Inbound[0], to.Outbound[0]));
            Assert.Throws<ArgumentException>(() => junction.AddLane(added, to.Outbound[0]));
            Assert.That(junction.Lanes, Is.EqualTo(new[] { added }));
        }

        [Test]
        public void EndsAndGuidesAreChecked()
        {
            var junction = CreateJunction("Crossing", out var ends);
            var (lane, other) = (junction.Lanes[0], junction.Lanes[1]);
            var foreign = CreateJunction("Crossing", out _).Lanes[0];

            Assert.Throws<ArgumentNullException>(() => junction.ConnectLanes(null));
            Assert.Throws<ArgumentException>(() => junction.ConnectLanes(ends['W'], ends['W']));
            Assert.Throws<ArgumentException>(() => junction.ConnectLanes(ends['W'], default));
            Assert.Throws<ArgumentException>(() => junction.Through = (ends['W'], ends['W']));
            Assert.That(junction.Through, Is.Null);

            Assert.Throws<ArgumentNullException>(() => junction.AddGuide(null));
            Assert.Throws<ArgumentException>(() => junction.AddGuide(foreign));
            junction.AddGuide(lane);
            junction.AddGuide(other);
            Assert.Throws<InvalidOperationException>(() => junction.AddGuide(lane));
            junction.RemoveGuide(lane);
            Assert.Throws<ArgumentException>(() => junction.RemoveGuide(lane));
            Assert.That(junction.Guides, Is.EqualTo(new[] { other }));
            // A guide ends with its lane.
            junction.RemoveLane(other);
            Assert.That(junction.Guides, Is.Empty);

            var gone = CreateAvenue(F);
            gone.Dispose();
            Assert.Throws<ArgumentException>(() => junction.ConnectLanes(ends['W'], gone.GetEnd(SpineSide.End)));
        }

        // Edits --------------------
        [Test]
        public void TheLanesStayWhenARoadIsEdited()
        {
            var junction = CreateJunction("Wide", out var ends);
            var road = ends['W'].Avenue;
            var (before, lanes) = (Describe(junction, ends), junction.Lanes.ToArray());

            // The inner lane is interrupted, another one lies outside, and the road is moved.
            var inner = ends['W'].Inbound[1];
            var middle = road.Split(inner, 10f);
            road.Split(middle, 20f);
            road.RemoveLane(middle);
            road.AddLane((5f, 2.5f * W), (15f, 2.5f * W), W);
            ((Node)((Segment)road.Spine.Line).From).Position += new Vector2(0f, 4f);
            Assert.That(junction.Lanes, Is.EqualTo(lanes));
            Assert.That(Describe(junction, ends), Is.EqualTo(before));
            foreach (var lane in junction.Lanes) CheckNear(lane.Path.Hinges[0].Position, lane.Start.Position);

            // The outer lane goes, and the inner one is the outer one then. Vehicles still leave on both lanes.
            road.RemoveLane(ends['W'].Inbound[0]);
            Assert.That(Describe(junction, ends), Is.EqualTo(before.Where(lane => !lane.StartsWith("W0"))
                .Select(lane => lane.Replace("W1E", "W0E").Replace("W1N", "W0N"))));
        }

        // A lane that does not reach the junction any more is not connected.
        [Test]
        public void ALaneThatEndsBeforeIsNotConnected([Values] bool isReversed)
        {
            var junction = CreateJunction("Wide", out var ends, isReversed);
            var before = Describe(junction, ends);
            var road = ends['E'].Avenue;
            var inner = ends['E'].Outbound[1];

            road.MoveNode(inner.Start, (isReversed ? 10f : 20f, road.Spine.GetPlace(inner.Start).Side));
            Assert.That(Describe(junction, ends), Is.EqualTo(before.Where(lane => !lane.EndsWith("E1"))));
            Assert.That(ends['E'].Outbound.Count, Is.EqualTo(1));

            road.Dispose();
            Assert.That(junction.Ends.Count, Is.EqualTo(3));
            ends.Remove('E');
            Assert.That(Describe(junction, ends), Is.EqualTo(before.Where(lane => !lane.Contains('E'))));
        }

        // Both ends of one road can have lanes of their own, also while it is a single lane.
        [Test]
        public void ARoadCanReachTwoJunctions()
        {
            var road = CreateAvenue(F);
            var (first, second) = (new Junction(), new Junction());
            var before = new Avenue(CreateLine(new Vector2(-10f, -40f), new Vector2(-10f, -10f)), W, F);
            var after = new Avenue(CreateLine(new Vector2(70f, 10f), new Vector2(70f, 40f)), W, F);
            first.ConnectLanes(before.GetEnd(SpineSide.End), road.GetEnd(SpineSide.Start));
            second.ConnectLanes(road.GetEnd(SpineSide.End), after.GetEnd(SpineSide.Start));

            Assert.That((first.Lanes.Single().End, second.Lanes.Single().Start),
                Is.EqualTo((road.Lanes[0].Start, road.Lanes[0].End)));
            Assert.That(before.Lanes[0].Next.Single().Next.Single().Next.Single().Next.Single(),
                Is.SameAs(after.Lanes[0]));
            road.Split(road.Lanes[0], 20f);
            Assert.That(second.Lanes.Single().Previous.Single(), Is.SameAs(road.Lanes[1]));
            road.RemoveLane(road.Lanes[1]);
            Assert.That((first.Lanes.Count, second.Lanes.Count), Is.EqualTo((1, 0)));
        }

        [Test]
        public void LanesOfTheJunctionEndWithTheirNode()
        {
            var junction = CreateJunction("Crossing", out var ends);
            var before = Describe(junction, ends);

            ends['W'].Inbound[0].End.Dispose();
            Assert.That(ends['W'].Inbound.Count, Is.EqualTo(1));
            Assert.That(Describe(junction, ends), Is.EqualTo(before.Where(lane => !lane.StartsWith("W0"))
                .Select(lane => lane.StartsWith("W1") ? "W0" + lane[2..] : lane)));
        }

        [Test]
        public void AJunctionEndsWithItsLanes()
        {
            var junction = CreateJunction("Crossing", out var ends);
            var (lanes, road) = (junction.Lanes.ToArray(), ends['W'].Avenue);

            junction.Dispose();
            junction.Dispose();
            Assert.That((junction.IsDisposed, junction.Lanes.Count), Is.EqualTo((true, 0)));
            Assert.That(lanes.All(lane => lane.Path.IsDisposed && lane.Next.Count == 0));
            Assert.That((road.IsDisposed, road.Lanes.Count, road.Lanes[0].Start.IsDisposed),
                Is.EqualTo((false, 4, false)));
            Assert.Throws<ObjectDisposedException>(() => junction.ConnectLanes(ends.Values.ToArray()));
            Assert.Throws<ObjectDisposedException>(() =>
                junction.AddLane(ends['W'].Inbound[0], ends['E'].Outbound[0]));
        }
    }
}
