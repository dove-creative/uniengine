using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TrafficFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class AvenueTests
    {
        // Lanes --------------------
        [Test]
        public void LanesLieBesideTheSpine()
        {
            var avenue = CreateAvenue(B, B, F, F);

            Assert.That(avenue.Lanes.Select(avenue.GetDirection), Is.EqualTo(new[] { B, B, F, F }));
            Assert.That(avenue.Lanes.Select(lane => avenue.Spine.GetPlace(lane.Start)), Is.EqualTo(new SpinePoint[]
            {
                (Length, -4.5f), (Length, -1.5f), (0f, 1.5f), (0f, 4.5f),
            }));
            // The Spine goes to the east, and its right side is the south.
            CheckNear(avenue.Lanes[0].Start.Position, new Vector2(Length, 4.5f));
            CheckNear(avenue.Lanes[0].End.Position, new Vector2(0f, 4.5f));
            CheckNear(avenue.Lanes[3].Start.Position, new Vector2(0f, -4.5f));
            foreach (var lane in avenue.Lanes)
                Assert.That((lane.Width, lane.Avenue, lane.Junction, lane.Path.Length),
                    Is.EqualTo((W, avenue, (Junction)null, Length)));
        }

        // With an odd number of lanes the Spine lies in the middle of one, and alone it is the lane itself.
        [Test]
        public void TheSpineLiesInTheMiddleAtFirst()
        {
            Assert.That(GetSides(CreateAvenue(B, F, F)), Is.EqualTo(new[] { -3f, 0f, 3f }));
            Assert.That(GetSides(CreateAvenue(F)), Is.EqualTo(new[] { 0f }));

            // It stays where it is afterwards.
            var avenue = CreateAvenue(F, F);
            var added = avenue.AddLane(F, 4.5f, W);
            Assert.That(GetSides(avenue), Is.EqualTo(new[] { -1.5f, 1.5f, 4.5f }));
            avenue.RemoveLane(added);
            avenue.RemoveLane(avenue.Lanes[1]);
            Assert.That(GetSides(avenue), Is.EqualTo(new[] { -1.5f }));

            static float[] GetSides(Avenue avenue) =>
                avenue.Lanes.Select(lane => avenue.Spine.GetPlace(lane.Start).Side).ToArray();
        }

        [Test]
        public void ALaneFollowsTheShapeOfTheSpine([Values] LaneDirection direction)
        {
            // A quarter of a circle would have the same distance everywhere, and so has every offset of a curve.
            var line = CreateCurve(Vector2.Zero, new Vector2(30f, 0f), new Vector2(30f, 30f));
            var avenue = new Avenue(line);
            var lane = avenue.AddLane(direction, 4f, W);

            foreach (var hinge in lane.Path.Hinges)
                Assert.That(GetDistance(line, hinge.Position), Is.EqualTo(4f).Within(0.01f));
            // To the right of a line that turns left, the way is longer.
            Assert.That(lane.Path.Length, Is.EqualTo(line.Length + 4f * MathF.PI / 2f).Within(0.05f));
            var (first, last) = direction == F ? (lane.Start, lane.End) : (lane.End, lane.Start);
            CheckNear(first.Position, new Vector2(0f, -4f), 0.05f);
            CheckNear(last.Position, new Vector2(34f, 30f), 0.05f);
        }

        [Test]
        public void ALaneCanMoveOver()
        {
            var avenue = new Avenue(CreateLine());
            var lane = avenue.AddLane((10f, 1f), (30f, 4f), W);

            Assert.That((avenue.GetDirection(lane), lane.Path.Hinges.Count), Is.EqualTo((F, 41)));
            foreach (var hinge in lane.Path.Hinges)
            {
                var side = 4f - 3f * Fade(hinge.Position.X, 10f, 30f);
                Assert.That(-hinge.Position.Y, Is.EqualTo(side).Within(1e-3f), $"{hinge.Position}");
            }

            // The other way around it drives through the same places.
            var other = avenue.AddLane((30f, 1f), (10f, -2f), W);
            Assert.That(avenue.GetDirection(other), Is.EqualTo(B));
            CheckNear(other.Path.Hinges[0].Position, new Vector2(30f, -1f));
            CheckNear(other.Path.Hinges[20].Position, new Vector2(20f, 0.5f));
        }

        [Test]
        public void LanesWithACommonNodeGoOnIntoEachOther()
        {
            var avenue = CreateAvenue(F, B);
            var (first, back) = (avenue.Lanes[0], avenue.Lanes[1]);
            var second = avenue.Split(first, 20f);
            var before = avenue.Split(back, 20f);

            Assert.That(first.End, Is.SameAs(second.Start));
            Assert.That((first.Next.Single(), second.Previous.Single()), Is.EqualTo((second, first)));
            Assert.That((first.Previous.Count, second.Next.Count), Is.EqualTo((0, 0)));
            Assert.That((first.Path.Length, second.Path.Length), Is.EqualTo((20f, 40f)));
            // The vehicles come from the end of the Spine, so that the divided lane is the one there.
            Assert.That(back.Next.Single(), Is.SameAs(before));
            Assert.That((back.Path.Length, before.Path.Length), Is.EqualTo((40f, 20f)));
            Assert.That((avenue.GetDirection(back), avenue.GetDirection(before)), Is.EqualTo((B, B)));

            // Another way to say it.
            avenue.RemoveLane(second);
            var again = avenue.AddLane(first.End, avenue.Spine.AddNode((50f, -1.5f)), W);
            Assert.That(first.Next.Single(), Is.SameAs(again));
        }

        [Test]
        public void ARemovedLaneLeavesNothing()
        {
            var avenue = CreateAvenue(F, F);
            var middle = avenue.Split(avenue.Lanes[0], 20f);
            var last = avenue.Split(middle, 40f);
            var (start, end) = (middle.Start, middle.End);
            var spare = avenue.Spine.AddNode((30f, 9f));

            avenue.RemoveLane(middle);
            Assert.That((middle.Path.IsDisposed, start.IsDisposed, end.IsDisposed), Is.EqualTo((true, false, false)));
            Assert.That((middle.Next.Count, avenue.Lanes[0].Next.Count, last.Previous.Count), Is.EqualTo((0, 0, 0)));

            avenue.RemoveLane(last);
            Assert.That((end.IsDisposed, start.IsDisposed, spare.IsDisposed), Is.EqualTo((true, false, false)));
            Assert.That(avenue.Spine.Nodes.Count, Is.EqualTo(5));
        }

        [Test]
        public void ANodeCanMoveWithItsLanes()
        {
            var avenue = CreateAvenue(F, F);
            var (first, second) = (avenue.Lanes[1], avenue.Split(avenue.Lanes[1], 20f));

            avenue.MoveNode(first.End, (30f, 3f));
            CheckNear(first.End.Position, new Vector2(30f, -3f));
            CheckNear(first.Path.Hinges[^1].Position, new Vector2(30f, -3f));
            CheckNear(second.Path.Hinges[0].Position, new Vector2(30f, -3f));
            Assert.That(avenue.Spine.GetPlace(first.End), Is.EqualTo(new SpinePoint(30f, 3f)));

            // It would reach the lane beside it, or pass its other end.
            Assert.Throws<InvalidOperationException>(() => avenue.MoveNode(first.End, (30f, 1f)));
            Assert.Throws<ArgumentException>(() => avenue.MoveNode(first.End, (0f, 3f)));
            Assert.Throws<ArgumentException>(() => avenue.MoveNode(new Node(), (30f, 3f)));
            Assert.That(avenue.Spine.GetPlace(first.End), Is.EqualTo(new SpinePoint(30f, 3f)));
        }

        // Checks --------------------
        [Test]
        public void LanesDoNotOverlap()
        {
            var avenue = CreateAvenue(B, F);

            Assert.Throws<InvalidOperationException>(() => avenue.AddLane(F, 4.4f, W));
            Assert.Throws<InvalidOperationException>(() => avenue.AddLane(F, 1.5f, W));
            // Only halfway it is too near.
            Assert.Throws<InvalidOperationException>(() => avenue.AddLane((10f, -4.5f), (20f, 4.5f), W));
            Assert.DoesNotThrow(() => avenue.AddLane(F, 4.25f, 2.5f));
            Assert.That(avenue.Lanes.Count, Is.EqualTo(3));

            // One behind the other they do not touch.
            var other = new Avenue(CreateLine());
            other.AddLane((0f, 0f), (20f, 0f), W);
            other.AddLane((20f, 0f), (40f, 0f), W);
            Assert.That(other.Lanes[0].Next, Is.Empty);
        }

        [Test]
        public void PlacesAndNodesAreChecked()
        {
            var avenue = CreateAvenue(F);
            var lane = avenue.Lanes[0];

            foreach (var along in new[] { -1f, 61f, 0.05f, 59.95f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => avenue.Spine.AddNode((along, 0f)), $"{along}");
            foreach (var side in new[] { float.NaN, float.NegativeInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => avenue.Spine.AddNode((10f, side)));
            foreach (var width in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => avenue.AddLane(F, 9f, width));
            foreach (var along in new[] { 0f, 0.05f, 60f, 70f, float.NaN })
                Assert.Throws<ArgumentOutOfRangeException>(() => avenue.Split(lane, along));
            foreach (var shoulder in new[] { -1f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => avenue.Shoulder = shoulder);
            Assert.Throws<ArgumentException>(() => avenue.AddLane((10f, 9f), (10.05f, 9f), W));

            // Nodes of nobody, and lanes of another Avenue.
            Assert.Throws<ArgumentException>(() => avenue.Spine.GetPlace(new Node()));
            Assert.Throws<ArgumentException>(() => avenue.AddLane(new Node(new Vector2(30f, 9f)), lane.End, W));
            Assert.Throws<ArgumentException>(() => avenue.RemoveLane(CreateAvenue(F).Lanes[0]));
            Assert.Throws<ArgumentException>(() => CreateAvenue(F).Split(lane, 30f));
            Assert.Throws<ArgumentNullException>(() => avenue.RemoveLane(null));
            Assert.Throws<ArgumentNullException>(() => avenue.AddLane(null, lane.End, W));
            Assert.Throws<ArgumentNullException>(() => avenue.AddLane(lane.Start, null, W));
            Assert.Throws<ArgumentNullException>(() => new Avenue(null));
            Assert.Throws<ArgumentNullException>(() => new Avenue(CreateLine(), W, null));
            Assert.Throws<ArgumentException>(() => new Avenue(CreateLine(0.1f)));
            Assert.That((avenue.Lanes.Count, avenue.Spine.Nodes.Count), Is.EqualTo((1, 2)));
        }

        // One lane comes to a Node, and one leaves it.
        [Test]
        public void ANodeJoinsTwoLanesOfTheSameWidth()
        {
            var avenue = CreateAvenue(F);
            var first = avenue.Lanes[0];
            var second = avenue.Split(first, 20f);
            var free = avenue.Spine.AddNode((40f, 6f));

            Assert.Throws<InvalidOperationException>(() => avenue.AddLane(first.End, free, W));
            Assert.Throws<InvalidOperationException>(() => avenue.AddLane(free, second.End, W));
            avenue.RemoveLane(second);
            Assert.Throws<ArgumentException>(() => avenue.AddLane(first.End, free, 2f));
            // It would drive back.
            Assert.Throws<InvalidOperationException>(() =>
                avenue.AddLane(first.End, avenue.Spine.AddNode((5f, 6f)), W));
            Assert.DoesNotThrow(() => avenue.AddLane(first.End, free, W));
            Assert.Throws<InvalidOperationException>(() => avenue.Split(avenue.Lanes[1], 30f));
        }

        // Shape --------------------
        [Test]
        public void EverythingFollowsTheLine()
        {
            var line = CreateLine();
            var avenue = new Avenue(line, W, B, F);
            avenue.Split(avenue.Lanes[1], 20f);

            ((Node)line.To).Position = new Vector2(0f, Length);
            CheckNear(avenue.Lanes[1].End.Position, new Vector2(1.5f, 20f));
            CheckNear(avenue.Lanes[2].End.Position, new Vector2(1.5f, Length));
            CheckNear(avenue.Lanes[0].Path.Hinges[0].Position, new Vector2(-1.5f, Length));
            Assert.That(avenue.Spine.GetDirection(10f), Is.EqualTo(Vector2.UnitY));
            CheckNear(avenue.Spine.GetPosition((30f, 2f)), new Vector2(2f, 30f));
        }

        // Nodes at the end of the line stay there, and the others keep their distance along it.
        [Test]
        public void ALineCanGetLongerAndShorter()
        {
            var line = CreateLine();
            var avenue = new Avenue(line, W, B, F);
            var second = avenue.Split(avenue.Lanes[1], 20f);
            var end = (Node)line.To;

            end.Position = new Vector2(100f, 0f);
            Assert.That((avenue.Spine.Length, second.Path.Length), Is.EqualTo((100f, 80f)));
            Assert.That(avenue.Spine.GetPlace(second.End), Is.EqualTo(new SpinePoint(100f, 1.5f)));
            CheckNear(second.End.Position, new Vector2(100f, -1.5f));

            // There is no place for the second lane any more, until the line is long enough again.
            end.Position = new Vector2(20f, 0f);
            Assert.That((avenue.Spine.IsFit, avenue.Spine.Length), Is.EqualTo((false, 100f)));
            Assert.That(avenue.Lanes.All(lane => lane.Path.Hinges.Count == 0));
            end.Position = new Vector2(25f, 0f);
            Assert.That((avenue.Spine.IsFit, avenue.Spine.Length, second.Path.Length), Is.EqualTo((true, 25f, 5f)));
        }

        // Neighbors --------------------
        [Test]
        public void ALaneGoesOnInAnotherAvenue()
        {
            var avenue = CreateAvenue(B, F, F);
            var leaving = avenue.Lanes[2];
            var line = CreateCurve(leaving.End, new Vector2(75f, -3f), new Node(new Vector2(90f, -25f)));
            var branch = new Avenue(line);
            var lane = branch.Continue(leaving);

            Assert.That((leaving.Next.Single(), lane.Previous.Single()), Is.EqualTo((lane, leaving)));
            Assert.That((branch.GetDirection(lane), lane.Width), Is.EqualTo((F, W)));
            Assert.That(branch.Spine.GetPlace(lane.Start), Is.EqualTo(new SpinePoint(0f, 0f)));
            Assert.That(branch.Spine.GetPlace(lane.End), Is.EqualTo(new SpinePoint(line.Length, 0f)));
            // The Node belongs to the first Avenue.
            Assert.Throws<ArgumentException>(() => branch.MoveNode(lane.Start, (0f, 1f)));

            // The line of the first one moves, and the Node takes the second one with it.
            var before = leaving.End.Position;
            ((Node)((Segment)avenue.Spine.Line).To).Position = new Vector2(Length, 5f);
            Assert.That(Vector2.Distance(before, leaving.End.Position), Is.GreaterThan(1f));
            CheckNear(lane.Path.Hinges[0].Position, leaving.End.Position);
        }

        // Lanes that leave together also lie beside each other afterwards, wherever the Spine starts.
        [TestCase(1.5f)]
        [TestCase(3f)]
        [TestCase(0f)]
        public void LanesLeaveTogether(float side)
        {
            var avenue = CreateAvenue(F, F);
            var node = avenue.Spine.AddNode((Length, side));
            var branch = new Avenue(CreateCurve(node, new Vector2(80f, -side), new Node(new Vector2(100f, 20f))));
            foreach (var lane in avenue.Lanes) branch.Continue(lane);

            Assert.That(branch.Lanes.Select(lane => branch.Spine.GetPlace(lane.End).Side),
                Is.EqualTo(new[] { -1.5f - side, 1.5f - side }).Within(1e-3f));
            Assert.That(avenue.Lanes.Select(lane => lane.Next.Single()), Is.EqualTo(branch.Lanes));
        }

        // Vehicles come out of the other Avenue, whichever way its Spine goes.
        [Test]
        public void ALaneComesFromAnotherAvenue([Values] bool isReversed)
        {
            var avenue = CreateAvenue(F);
            var arriving = avenue.Lanes[0];
            var (near, far) = (arriving.Start, new Node(new Vector2(-30f, -10f)));
            var corner = new Vector2(-15f, 0f);
            var ramp = new Avenue(isReversed ? CreateCurve(near, corner, far) : CreateCurve(far, corner, near));
            var lane = ramp.Continue(arriving);

            Assert.That(lane.Next.Single(), Is.SameAs(arriving));
            Assert.That((lane.End, ramp.GetDirection(lane)), Is.EqualTo((near, isReversed ? B : F)));
            CheckNear(lane.Start.Position, far.Position);
        }

        // Where both Spines do not meet at a right angle, the lanes bend from the places of one to those of the other.
        [Test]
        public void ASpineCanStartAtAnAngle()
        {
            var avenue = CreateAvenue(B, F);
            var node = avenue.Spine.AddNode((Length, 0f));
            var end = new Vector2(100f, 20f);
            var branch = new Avenue(new Segment(node, new Node(end)));
            foreach (var lane in avenue.Lanes) branch.Continue(lane);

            foreach (var (lane, side) in branch.Lanes.Zip(new[] { -1.5f, 1.5f }))
            {
                var (near, far) = branch.GetDirection(lane) == F ? (lane.Start, lane.End) : (lane.End, lane.Start);
                CheckNear(near.Position, new Vector2(Length, -side));
                Assert.That((lane.Path.Hinges[0].Position, lane.Path.Hinges[^1].Position),
                    Is.EqualTo((lane.Start.Position, lane.End.Position)));
                // Farther away it lies beside its own Spine.
                var way = Vector2.Normalize(end - node.Position);
                CheckNear(far.Position, end + GetRight(way) * side);
                CheckNear(branch.Spine.GetPosition((10f, side)), node.Position + way * 10f + GetRight(way) * side);
            }
        }

        // The other end of the lane is far away, but lies across the end of a Spine that is turned to it.
        [Test]
        public void ALaneGoesOnAtItsNearEnd([Values] LaneDirection direction)
        {
            var avenue = CreateAvenue(direction);
            var branch = new Avenue(CreateCurve(new Vector2(Length, 0f), new Vector2(75f, 0f), new Vector2(95f, 21f)));
            var (lane, next) = (avenue.Lanes[0], branch.Continue(avenue.Lanes[0]));

            Assert.That(direction == F ? next.Start : next.End, Is.SameAs(direction == F ? lane.End : lane.Start));
            Assert.That(branch.GetDirection(next), Is.EqualTo(direction));
            // Nothing lies beside its other end.
            var far = new Avenue(new Segment(new Node(new Vector2(-1f, 50f)), new Node(new Vector2(30f, 80f))));
            Assert.Throws<ArgumentException>(() => far.Continue(lane));
        }

        [Test]
        public void OnlyFreeEndsOfOtherAvenuesGoOn()
        {
            var avenue = CreateAvenue(F, F, F);
            var inner = avenue.Split(avenue.Lanes[1], 20f);
            avenue.RemoveLane(inner);
            var middle = avenue.Lanes[1];

            // It ends within its Avenue, and only leaves through a Junction.
            var branch = new Avenue(new Segment(middle.End, new Node(new Vector2(50f, 5f))));
            Assert.Throws<InvalidOperationException>(() => branch.Continue(middle));
            Assert.That((branch.Lanes.Count, branch.Spine.Nodes.Count), Is.EqualTo((0, 0)));

            // Its own lane, a lane that goes on already, one somewhere else, and back into the same Avenue.
            Assert.Throws<ArgumentException>(() => avenue.Continue(middle));
            Assert.Throws<ArgumentException>(() => branch.Continue(CreateAvenue(F).Lanes[0]));
            Assert.Throws<ArgumentNullException>(() => branch.Continue(null));
            var end = avenue.Lanes[2].End;
            var next = new Avenue(new Segment(end, new Node(end.Position + new Vector2(30f, 0f))));
            next.Continue(avenue.Lanes[2]);
            Assert.Throws<ArgumentException>(() => next.Continue(avenue.Lanes[2]));
            var back = new Avenue(new Segment(avenue.Lanes[0].End, new Node(new Vector2(30f, 20f))));
            Assert.Throws<ArgumentException>(() => back.Continue(avenue.Lanes[0]));

        }

        // Openings --------------------
        // The lanes are parts of the same ones as before, and are whole again afterwards.
        [Test]
        public void APartOfSomeLanesIsTakenOut()
        {
            var avenue = CreateAvenue(B, B, F, F);
            var lanes = avenue.Lanes.ToArray();
            var right = avenue.Open(20f, 30f, lanes[3], lanes[2]);
            var left = avenue.Open(25f, 40f, lanes[0]);
            var next = avenue.Open(40f, 45f, avenue.Lanes.Last(lane => avenue.Spine.GetPlace(lane.Start) is (30f, 4.5f)));

            Assert.That((right.IsRight, right.From, right.To, right.Side, left.IsRight, next.IsRight),
                Is.EqualTo((true, 20f, 30f, (SpineSide?)null, false, true)));
            Assert.That((avenue.Lanes.Count, avenue.Openings.Count), Is.EqualTo((8, 3)));
            Assert.That(avenue.Lanes.Take(4), Is.EqualTo(lanes));
            Assert.That(avenue.Rows.Select(row => row.Count), Is.EqualTo(new[] { 2, 1, 2, 3 }));
            foreach (var (before, behind) in right.Lanes)
                Assert.That((avenue.Spine.GetPlace(before.End).Along, avenue.Spine.GetPlace(behind.Start).Along),
                    Is.EqualTo((20f, 30f)));
            Assert.That(left.Lanes.Select(pair => avenue.Spine.GetPlace(pair.Before.End).Along), Is.EqualTo(new[] { 40f }));
            Assert.That((right.GetEnd(SpineSide.End).Inbound.Count, right.GetEnd(SpineSide.Start).Outbound.Count,
                left.GetEnd(SpineSide.Start).Inbound.Count), Is.EqualTo((2, 2, 1)));

            // The one of a Junction lies along the Spine.
            var junction = new Junction();
            var through = junction.AddLane(right.Lanes[0].Before, right.Lanes[0].Behind);
            ((Node)((Segment)avenue.Spine.Line).To).Position = new Vector2(0f, Length);
            foreach (var hinge in through.Path.Hinges) Assert.That(hinge.Position.X, Is.EqualTo(1.5f).Within(0.001f));

            foreach (var opening in new[] { right, next, left }) avenue.Close(opening);
            Assert.That((avenue.Openings.Count, junction.Lanes.Count), Is.EqualTo((0, 0)));
            Assert.That(avenue.Lanes, Is.EqualTo(lanes));
            Assert.That(avenue.Lanes.Select(lane => lane.Path.Length), Is.All.EqualTo(Length).Within(0.001f));
            Assert.That(avenue.Spine.Nodes.Count, Is.EqualTo(8));
        }

        [Test]
        public void OnlyOuterLanesHaveAnOpening()
        {
            var avenue = CreateAvenue(F, F, F);
            Assert.Throws<ArgumentException>(() => avenue.Open(20f, 30f, avenue.Lanes[1]));
            Assert.Throws<ArgumentOutOfRangeException>(() => avenue.Open(30f, 30f, avenue.Lanes[2]));
            Assert.Throws<ArgumentOutOfRangeException>(() => avenue.Open(20f, Length, avenue.Lanes[2]));
            Assert.Throws<ArgumentOutOfRangeException>(() => avenue.Open(20f, 30f));
            Assert.Throws<ArgumentException>(() => avenue.Open(SpineSide.End, avenue.Lanes[2]));
            Assert.Throws<ArgumentNullException>(() => avenue.Close(null));
            Assert.That((avenue.Lanes.Count, avenue.Openings.Count), Is.EqualTo((3, 0)));

            avenue.RemoveLane(avenue.Split(avenue.Lanes[1], 20f));
            Assert.Throws<InvalidOperationException>(() => avenue.Open(SpineSide.End, avenue.Lanes[1]));
            avenue.RemoveLane(avenue.Split(avenue.Lanes[2], 20f));
            Assert.Throws<ArgumentException>(() => avenue.Open(SpineSide.Start, avenue.Lanes[2]));
            var opening = avenue.Open(SpineSide.End, avenue.Lanes[1], avenue.Lanes[2]);
            Assert.That((opening.IsRight, opening.From, opening.To), Is.EqualTo((true, 20f, 20f)));
            Assert.Throws<InvalidOperationException>(() => avenue.Open(SpineSide.End, avenue.Lanes[2]));
            avenue.Close(opening);
            Assert.Throws<ArgumentException>(() => avenue.Close(opening));
        }

        // Ends --------------------
        [Test]
        public void AnEndKnowsItsLanesFromTheRight()
        {
            var avenue = CreateAvenue(B, B, F, F);
            var (start, end) = (avenue.GetEnd(SpineSide.Start), avenue.GetEnd(SpineSide.End));
            var lanes = avenue.Lanes;

            Assert.That(end.Inbound, Is.EqualTo(new[] { lanes[3], lanes[2] }));
            Assert.That(end.Outbound, Is.EqualTo(new[] { lanes[0], lanes[1] }));
            Assert.That(start.Inbound, Is.EqualTo(new[] { lanes[0], lanes[1] }));
            Assert.That(start.Outbound, Is.EqualTo(new[] { lanes[3], lanes[2] }));
            Assert.That((end.Avenue, end.Side), Is.EqualTo((avenue, SpineSide.End)));
            Assert.That((start.Angle, MathF.Abs(end.Angle)), Is.EqualTo((0f, 180f)));
            Assert.That((start == avenue.GetEnd(SpineSide.Start), start == end), Is.EqualTo((true, false)));

            // What ends before is not there, nor what goes on in another Avenue.
            avenue.RemoveLane(avenue.Split(lanes[3], 30f));
            var next = new Avenue(new Segment(lanes[2].End, new Node(new Vector2(90f, -1.5f))));
            next.Continue(lanes[2]);
            Assert.That((end.Inbound.Count, end.Outbound.Count, next.GetEnd(SpineSide.Start).Outbound.Count),
                Is.EqualTo((0, 2, 0)));
        }

        // Lifetime --------------------
        [Test]
        public void AnAvenueEndsWithItsLine([Values] bool isLine)
        {
            var line = CreateLine();
            var avenue = new Avenue(line, W, B, F);
            var (lane, spare) = (avenue.Lanes[0], avenue.Spine.AddNode((30f, 0f)));
            var start = lane.Start;

            if (isLine) line.Dispose();
            else avenue.Dispose();
            avenue.Dispose();

            Assert.That((avenue.IsDisposed, line.IsDisposed, avenue.Lanes.Count), Is.EqualTo((true, isLine, 0)));
            Assert.That((lane.Path.IsDisposed, start.IsDisposed, spare.IsDisposed), Is.EqualTo((true, true, true)));
            if (!isLine) Assert.That(((EventHub<int>)line.EventHub).ConnectionCount, Is.Zero);
            Assert.Throws<ObjectDisposedException>(() => avenue.AddLane(F, 9f, W));
            Assert.Throws<ObjectDisposedException>(() => avenue.Spine.AddNode((1f, 1f)));
            if (isLine) Assert.Throws<ArgumentException>(() => new Avenue(line));
        }

        // The Avenue that went on from there keeps the Node, and has the place in its own hands from now on.
        // The lanes of both Avenues that lie there.
        [Test]
        public void LanesEndWithTheirNode([Values] bool isBranch)
        {
            var avenue = CreateAvenue(F, F, F);
            var (outer, node) = (avenue.Lanes[2], avenue.Lanes[2].End);
            var branch = new Avenue(CreateCurve(node, new Vector2(75f, -3f), new Node(new Vector2(85f, -20f))));
            if (isBranch) branch.Continue(outer);
            var others = avenue.Lanes.Take(2).ToArray();
            var free = avenue.Spine.AddNode((30f, 10f));

            free.Dispose();
            node.Dispose();
            Assert.That(avenue.Lanes, Is.EqualTo(others));
            Assert.That(outer.Path.IsDisposed && branch.Lanes.Count == 0);
            Assert.That(avenue.Spine.Nodes.Count, Is.EqualTo(4));

            // The same without its path.
            others[0].Path.Dispose();
            Assert.That(avenue.Lanes, Is.EqualTo(new[] { others[1] }));
            others[1].Path.DisconnectNode(ConnectionSide.From);
            Assert.That(avenue.Lanes, Is.Empty);
            Assert.DoesNotThrow(branch.Dispose);
            Assert.DoesNotThrow(avenue.Dispose);
        }

        [Test]
        public void ANodeGoesOverToTheAvenueThatIsLeft()
        {
            var avenue = CreateAvenue(F);
            var node = avenue.Lanes[0].End;
            var far = new Node(new Vector2(100f, 0f));
            var next = new Avenue(new Segment(new Node(new Vector2(Length, 0f)), far));
            var lane = next.Continue(avenue.Lanes[0]);

            avenue.Dispose();
            Assert.That((node.IsDisposed, lane.Path.IsDisposed, lane.Previous.Count), Is.EqualTo((false, false, 0)));
            CheckNear(node.Position, new Vector2(Length, 0f));
            Assert.DoesNotThrow(() => next.MoveNode(node, (0f, 1f)));
            CheckNear(node.Position, new Vector2(Length, -1f));

            next.Dispose();
            Assert.That(node.IsDisposed);
        }

        // A line that starts at a Node of the Avenue goes on without it, and the Node ends with the line.
        [Test]
        public void ANodeWaitsForTheLineThatStartsThere()
        {
            var avenue = CreateAvenue(F);
            var node = avenue.Lanes[0].End;
            var line = new Segment(node, new Node(new Vector2(100f, 0f)));

            avenue.Dispose();
            Assert.That((node.IsDisposed, line.IsDisposed), Is.EqualTo((false, false)));
            line.Dispose();
            Assert.That(node.IsDisposed);
        }

        private static float GetDistance(Segment line, Vector2 point) =>
            line.Hinges.Zip(line.Hinges.Skip(1), (from, to) =>
            {
                var way = to.Position - from.Position;
                var rate = Math.Clamp(Vector2.Dot(point - from.Position, way) / way.LengthSquared(), 0f, 1f);
                return Vector2.Distance(point, from.Position + way * rate);
            }).Min();
    }
}
