using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Infrastructure;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class LineTests
    {
        // Added points --------------------
        [Test]
        public void PartsStayEqualWhenTheLineGrows()
        {
            var (from, to) = (new Node(), new Node(new Vector3(4f, 0f, 0f)));
            using var line = CreateLine(from, to);
            var points = line.Divide(4);
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 1f, 2f, 3f, 4f }));
            Assert.That(line.Points.Skip(1).Take(3), Is.EqualTo(points));

            to.Position = new Vector3(8f, 0f, 0f);
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 2f, 4f, 6f, 8f }));
            Assert.That(line.Divide(1), Is.Empty);
        }

        [Test]
        public void PointsKeepTheirLocation()
        {
            var (from, to) = (new Node(), new Node(new Vector3(0f, 4f, 0f)));
            using var line = CreateLine(from, to);
            var below = line.AddPoint(new Location(0.5f, isForward: false));
            line.AddPoint(new Location(1f));
            line.AddPoint(new Location(0.5f, LocationKind.Rate));
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 1f, 2f, 3.5f, 4f }));

            to.Position = new Vector3(0f, 6f, 0f);
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 1f, 3f, 5.5f, 6f }));

            // A point outside of a short line is only left out for the time.
            var points = line.Points;
            to.Position = new Vector3(0f, 0.8f, 0f);
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 0.3f, 0.4f, 0.8f }).Within(1e-5f));
            Assert.That(points.Select(point => point.IsActive), Is.EqualTo(new[] { true, false, true, true, true }));
            to.Position = new Vector3(0f, 4f, 0f);
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 1f, 2f, 3.5f, 4f }));
            Assert.That(line.Points, Is.EqualTo(points));

            below.Location = new Location(0.5f);
            Assert.That(line.Points[1], Is.SameAs(below));
            Assert.That(below.Position, Is.EqualTo(new Vector3(0f, 0.5f, 0f)));
        }

        [Test]
        public void OnlyOnePointHasAPlace()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            var ends = line.Points;
            var first = line.AddPoint(new Location(2f));
            var second = line.AddPoint(new Location(2.00001f));
            Assert.That(line.Points, Is.EqualTo(new Point[] { ends[0], first, ends[1] }));
            Assert.That(second.IsActive, Is.False);

            first.Location = new Location(1f);
            Assert.That(line.Points, Is.EqualTo(new Point[] { ends[0], first, second, ends[1] }));

            // The line gives its own points up for the others, and gets them back.
            second.Location = new Location(3.99995f);
            Assert.That(line.Points, Is.EqualTo(new Point[] { ends[0], first, second }));
            Assert.That(second.Distance, Is.EqualTo(4f));

            second.Dispose();
            Assert.That(line.Points, Is.EqualTo(new Point[] { ends[0], first, ends[1] }));
            Assert.That((second.IsDisposed, second.IsActive), Is.EqualTo((true, false)));
        }

        [Test]
        public void PointsAreHoldsOnTheSegment()
        {
            var to = new Node(new Vector3(4f, 0f, 0f));
            using var line = CreateLine(new Node(), to);
            var point = line.AddPoint(new Location(0.25f, LocationKind.Rate));
            using var brace = new Segment(point.Hold, new Node(new Vector3(1f, 2f, 0f)));
            Assert.That(brace.Length, Is.EqualTo(2f));

            to.Position = new Vector3(8f, 0f, 0f);
            Assert.That(point.Hold.Position, Is.EqualTo(point.Position));
            point.Location = new Location(5f);
            Assert.That(point.Hold.Position, Is.EqualTo(new Vector3(5f, 0f, 0f)));
            Assert.That(brace.From, Is.SameAs(point.Hold));

            var hold = point.Hold;
            point.Dispose();
            Assert.That(hold.IsDisposed, Is.True);
            Assert.Throws<ObjectDisposedException>(() => _ = point.Hold);
        }

        // Paths --------------------
        [Test]
        public void PointsGoAroundCorners()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(3f, 0f, 0f), new Vector3(3f, 0f, 3f));
            line.AddPoints(1.5f, 4.5f);

            Assert.That(line.Points.Select(point => (point.Position, point.Distance, point.IsCorner, point.Origin)),
                Is.EqualTo(new[]
                {
                    (Vector3.Zero, 0f, false, PointOrigin.End),
                    (new Vector3(1.5f, 0f, 0f), 1.5f, false, PointOrigin.Added),
                    (new Vector3(3f, 0f, 0f), 3f, true, PointOrigin.Corner),
                    (new Vector3(3f, 0f, 1.5f), 4.5f, false, PointOrigin.Added),
                    (new Vector3(3f, 0f, 3f), 6f, false, PointOrigin.End),
                }));
            Assert.That(line.Points.Take(2).Select(point => point.Direction), Is.All.EqualTo(Vector3.UnitX));
            CheckNear(line.Points[2].Direction, Vector3.Normalize(new Vector3(1f, 0f, 1f)));
            Assert.That(line.Points[4].Direction, Is.EqualTo(Vector3.UnitZ));
            Assert.That(((ActualPoint)line.Points[2]).Hold.Position, Is.EqualTo(new Vector3(3f, 0f, 0f)));
        }

        [Test]
        public void OnlyRealCornersAreCorners()
        {
            var middle = new Node(new Vector3(2f, 0f, 0f));
            using var line = CreateLine(new Node(), middle, new Node(new Vector3(5f, 0f, 0f)));
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 5f }));

            middle.Position = new Vector3(2f, 1f, 0f);
            var corner = line.Points.Single(point => point.IsCorner);

            // The corner is the same one as before when the line gets it back.
            middle.Position = new Vector3(2f, 0f, 0f);
            Assert.That((line.Points.Count, corner.IsActive), Is.EqualTo((2, false)));
            middle.Position = new Vector3(3f, -1f, 0f);
            Assert.That(line.Points[1], Is.SameAs(corner));

            // An added point can be at a corner.
            var point = line.AddPoint(new Location(corner.Distance));
            Assert.That(line.Points[1], Is.SameAs(point));
            Assert.That(point.IsCorner, Is.True);
        }

        [Test]
        public void EachCornerKeepsItsPoint()
        {
            var nodes = new[] { 0f, 2f, 4f, 6f }.Select((x, i) => new Node(new Vector3(x, i % 2, 0f))).ToArray();
            using var line = CreateLine(nodes);
            var points = line.Points;

            // Without the first corner the second one is still the second one.
            nodes[1].Position = Vector3.Lerp(nodes[0].Position, nodes[2].Position, 0.5f);
            Assert.That(line.Points, Is.EqualTo(new[] { points[0], points[2], points[3] }));
            nodes[1].Position = new Vector3(2f, 3f, 0f);
            Assert.That(line.Points, Is.EqualTo(points));

            var route = (Route<Vector3, Quaternion>)line.Segment;
            route.Remove(route.Views[0].Source);
            Assert.That(line.Points, Is.EqualTo(new[] { points[0], points[2], points[3] }));
            route.Remove(route.Views[0].Source);
            Assert.That(line.Points, Is.EqualTo(new[] { points[0], points[3] }));
            Assert.That(points.Select(point => point.IsDisposed), Is.EqualTo(new[] { false, true, false, false }));
        }

        [Test]
        public void RoutesAreFollowedInTheirOwnDirection()
        {
            var nodes = new[] { new Node(), new Node(new Vector3(2f, 0f, 0f)), new Node(new Vector3(2f, 0f, 1f)) };
            var inner = new Route<Vector3, Quaternion>();
            // The second segment was drawn the other way round.
            inner.Append(new SegmentView(new Segment(nodes[0], nodes[1]), true));
            inner.Append(new SegmentView(new Segment(nodes[2], nodes[1]), false));
            var outer = new Route<Vector3, Quaternion>();
            outer.Append(new SegmentView(inner, false));

            using var forward = new Line(inner);
            using var backward = new Line(outer);
            var expected = nodes.Select(node => node.Position).ToArray();
            Assert.That(forward.Points.Select(point => point.Position), Is.EqualTo(expected));
            Assert.That(backward.Points.Select(point => point.Position), Is.EqualTo(expected.Reverse()));
        }

        [Test]
        public void RoutesCanGrowAndShrink()
        {
            var corner = new Node(new Vector3(2f, 0f, 0f));
            var route = new Route<Vector3, Quaternion>();
            using var line = new Line(route);
            Assert.That(line.Points, Is.Empty);
            Assert.That(line.Length, Is.Zero);

            route.Append(new SegmentView(new Segment(new Node(), corner), true));
            Assert.That(line.Length, Is.EqualTo(2f));

            var second = new Segment(corner, new Node(new Vector3(2f, 3f, 0f)));
            route.Append(new SegmentView(second, true));
            Assert.That(line.Length, Is.EqualTo(5f));

            route.Remove(second);
            Assert.That(line.Length, Is.EqualTo(2f));
        }

        [Test]
        public void LinesWithoutLengthHaveNoPoints()
        {
            var to = new Node();
            using var line = CreateLine(new Node(), to);
            line.Divide(3);
            Assert.That(line.Points, Is.Empty);

            to.Position = new Vector3(3f, 0f, 0f);
            Assert.That(line.Points.Count, Is.EqualTo(4));

            to.Position = Vector3.Zero;
            Assert.That(line.Points, Is.Empty);
        }

        // Parents --------------------
        [Test]
        public void ChildrenFollowThePointsOfTheirParent()
        {
            using var parent = CreateLine(Vector3.Zero, new Vector3(6f, 0f, 0f)).AddPoints(2f);
            using var child = new Line(
                new Segment(new Node(new Vector3(0f, 1f, 0f)), new Node(new Vector3(0f, 7f, 0f))), parent);
            Assert.That(child.Points.Cast<FollowPoint>().Select(point => point.Parent), Is.EqualTo(parent.Points));
            Assert.That(child.Points[1].Position, Is.EqualTo(new Vector3(0f, 3f, 0f)));

            ((ActualPoint)parent.Points[1]).Location = new Location(3f);
            Assert.That(GetDistances(child), Is.EqualTo(new[] { 0f, 3f, 6f }));

            var follower = (FollowPoint)child.Points[1];
            var added = parent.AddPoint(new Location(5f));
            Assert.That(GetDistances(child), Is.EqualTo(new[] { 0f, 3f, 5f, 6f }));
            Assert.That(child.Points[1], Is.SameAs(follower));

            var other = child.Points[2];
            added.Dispose();
            Assert.That(GetDistances(child), Is.EqualTo(new[] { 0f, 3f, 6f }));
            Assert.That(other.IsDisposed, Is.True);
        }

        [Test]
        public void FollowPointsCanBeMovedAlongTheLine()
        {
            using var parent = CreateLine(Vector3.Zero, new Vector3(6f, 0f, 0f)).AddPoints(2f);
            using var child = CreateLine(new Vector3(0f, 1f, 0f), new Vector3(6f, 1f, 0f), parent);
            var points = child.Points.Cast<FollowPoint>().ToArray();

            points[1].DeltaPosition = 0.5f;
            Assert.That(GetDistances(child), Is.EqualTo(new[] { 0f, 2.5f, 6f }));
            ((ActualPoint)parent.Points[1]).Location = new Location(3f);
            Assert.That(points[1].Position, Is.EqualTo(new Vector3(3.5f, 1f, 0f)));

            // The child needs an end of its own when the point there moves away.
            points[2].DeltaPosition = -1f;
            Assert.That(GetDistances(child), Is.EqualTo(new[] { 0f, 3.5f, 5f, 6f }));
            Assert.That(child.Points[3].Origin, Is.EqualTo(PointOrigin.End));
            Assert.That(child.Points[3], Is.InstanceOf<ActualPoint>());

            points[2].DeltaPosition = 1f;
            Assert.That((points[2].IsActive, child.Points.Count), Is.EqualTo((false, 3)));
            Assert.Throws<ArgumentOutOfRangeException>(() => points[2].DeltaPosition = float.NaN);
        }

        [Test]
        public void ChildrenHaveCornersOfTheirOwn()
        {
            using var parent = CreateLine(Vector3.Zero, new Vector3(6f, 0f, 0f)).AddPoints(1f, 4f);
            var nodes = new[] { Vector3.Zero, new Vector3(0f, 4f, 0f), new Vector3(2f, 4f, 0f) };
            using var child = new Line((IReadOnlySegment<Vector3, Quaternion>)CreateLine(nodes).Segment, parent);
            Assert.That(child.Points.Select(point => (point.Distance, point.IsCorner)), Is.EqualTo(new[]
            {
                (0f, false), (1f, false), (4f, true), (6f, false),
            }));
            Assert.That(child.Points, Is.All.InstanceOf<FollowPoint>());

            ((FollowPoint)child.Points[2]).DeltaPosition = -1f;
            Assert.That(child.Points.Select(point => (point.Distance, point.IsCorner)), Is.EqualTo(new[]
            {
                (0f, false), (1f, false), (3f, false), (4f, true), (6f, false),
            }));
        }

        [Test]
        public void ChildrenAreAsLongAsTheirParent()
        {
            var (from, to) = (new Node(), new Node(new Vector3(3f, 0f, 0f)));
            using var parent = CreateLine(from, to);
            Assert.Throws<ArgumentException>(() => CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f), parent));

            // Only the first one moves with the parent.
            using var child = new Line(new Segment(to, from), parent);
            using var other = CreateLine(Vector3.UnitY, new Vector3(3f, 1f, 0f), parent);
            var errors = new List<Exception>();
            ExceptionHandler.SetHandler(errors.Add);

            try
            {
                to.Position = new Vector3(0f, 5f, 0f);
                Assert.That(errors.Single(), Is.InstanceOf<InvalidOperationException>());
                Assert.That((child.Length, other.Length), Is.EqualTo((5f, 3f)));
                Assert.That(child.Points[0].Position, Is.EqualTo(to.Position));

                // The other one stays where it was from then on.
                to.Position = new Vector3(0f, 3f, 0f);
                parent.AddPoints(1f);
                Assert.That(GetDistances(child), Is.EqualTo(new[] { 0f, 1f, 3f }));
                Assert.That(GetDistances(other), Is.EqualTo(new[] { 0f, 3f }));
                Assert.That(errors.Count, Is.EqualTo(1));
            }
            finally
            {
                ExceptionHandler.SetHandler(null);
            }
        }

        // Pins --------------------
        // The second leg goes against the direction of the route.
        [TestCase(0, 1f, true, LocationKind.Distance, 1f)]
        [TestCase(0, 1f, false, LocationKind.Distance, 3f)]
        [TestCase(0, 0.25f, true, LocationKind.Rate, 1f)]
        [TestCase(1, 1f, true, LocationKind.Distance, 5f)]
        [TestCase(1, 0.5f, false, LocationKind.Distance, 4.5f)]
        [TestCase(1, 0.25f, false, LocationKind.Rate, 4.5f)]
        public void APointIsWhereItsPinIs(int leg, float value, bool isForward, LocationKind kind, float distance)
        {
            var nodes = new[] { new Node(), new Node(new Vector3(4f, 0f, 0f)), new Node(new Vector3(4f, 0f, 2f)) };
            var legs = new[] { new Segment(nodes[0], nodes[1]), new Segment(nodes[2], nodes[1]) };
            var route = new Route<Vector3, Quaternion>();
            route.Append(new SegmentView(legs[0], true));
            route.Append(new SegmentView(legs[1], false));
            using var line = new Line(route);
            using var pin = new SegmentPin<Vector3, Quaternion>(legs[leg], new Location(value, kind, isForward));
            var point = line.AddPoint(pin);

            Assert.That((point.Pin, point.Origin, point.IsActive), Is.EqualTo((pin, PointOrigin.Added, true)));
            Assert.That(point.Distance, Is.EqualTo(distance).Within(1e-5f));
            CheckNear(point.Position, pin.Position);
            foreach (var node in nodes)
            {
                node.Position += new Vector3(0.5f, -1f, 1f);
                CheckNear(point.Position, pin.Position);
            }

            // A route can also be a part of the way.
            var whole = new Route<Vector3, Quaternion>();
            whole.Append(new SegmentView(new Segment(new Node(new Vector3(-9f, 0f, 0f)), nodes[0]), true));
            whole.Append(new SegmentView(route, true));
            using var other = new Line(whole);
            using var end = new SegmentPin<Vector3, Quaternion>(route, new Location(0.5f, isForward: false));
            CheckNear(other.AddPoint(pin).Position, pin.Position);
            CheckNear(other.AddPoint(end).Position, end.Position);

            // The way goes on behind the leg, but not for this pin.
            pin.Location = new Location(legs[leg].Length + 0.5f);
            Assert.That((pin.IsValid, point.IsActive), Is.EqualTo((false, false)));
            pin.Location = new Location(legs[leg].Length + 0.5f, isForward: false);
            Assert.That((pin.IsValid, point.IsActive), Is.EqualTo((false, false)));
        }

        [Test]
        public void APointGoesAwayWithItsPin()
        {
            var (first, second) = (new Segment(new Node(), new Node(new Vector3(4f, 0f, 0f))),
                new Segment(new Node(), new Node(new Vector3(0f, 0f, 9f))));
            using var line = new Line(first);
            var pin = new SegmentPin<Vector3, Quaternion>(first, new Location(1f));
            var point = line.AddPoint(pin);
            var events = 0;
            line.EventHub.Connect(this).OnUpdatedWhen(LineEvents.Points, () => events++);

            // Beyond the end, on another segment, on none, and back.
            pin.Location = new Location(5f);
            Assert.That((point.IsActive, line.Points.Count, events), Is.EqualTo((false, 2, 1)));
            pin.Location = new Location(2f);
            Assert.That((point.IsActive, point.Distance, events), Is.EqualTo((true, 2f, 2)));
            pin.Connect(second, new Location(1f));
            Assert.That((point.IsActive, events), Is.EqualTo((false, 3)));
            pin.Connect(first, new Location(3f));
            pin.Disconnect();
            Assert.That((point.IsActive, events), Is.EqualTo((false, 5)));
            pin.Connect(first, new Location(3f));

            // The line does not own the pin, but the point ends with it.
            var other = line.AddPoint(pin);
            Assert.That((point.IsActive, other.IsActive, line.Points.Count), Is.EqualTo((true, false, 3)));
            point.Dispose();
            point.Dispose();
            Assert.That((point.IsDisposed, pin.IsDisposed, other.IsActive), Is.EqualTo((true, false, true)));
            pin.Dispose();
            Assert.That((other.IsDisposed, line.Points.Count, line.IsDisposed), Is.EqualTo((true, 2, false)));

            Assert.Throws<ArgumentException>(() => line.AddPoint(pin));
            Assert.Throws<ArgumentNullException>(() => line.AddPoint((ISegmentPin)null));
            using var last = new SegmentPin<Vector3, Quaternion>(first, new Location(1f));
            var end = line.AddPoint(last);
            line.Dispose();
            Assert.That((end.IsDisposed, last.IsDisposed), Is.EqualTo((true, false)));
            Assert.Throws<ObjectDisposedException>(() => line.AddPoint(last));
        }

        // Events --------------------
        [Test]
        public void EachMoveIsReportedOnce()
        {
            var corner = new Node(new Vector3(2f, 0f, 0f));
            using var line = CreateLine(new Node(), corner, new Node(new Vector3(2f, 0f, 2f)));
            var events = new List<LineEvents>();
            line.EventHub.Connect(this).OnUpdated(events.Add);

            corner.Position = new Vector3(3f, 0f, 0f);
            Assert.That(events, Is.EqualTo(new[] { LineEvents.Points, LineEvents.Settled }));

            line.Divide(5);
            Assert.That(events.Count, Is.EqualTo(4));

            var point = line.AddPoint(new Location(50f));
            point.Location = new Location(60f);
            line.Divide(1);
            Assert.That(events.Count, Is.EqualTo(4));

            ((Route<Vector3, Quaternion>)line.Segment).Views.Select(view => view.Source).Cast<Segment>().First()
                .Up = Vector3.UnitZ;
            Assert.That(events.Count, Is.EqualTo(6));
            Assert.That(line.Up, Is.EqualTo(Vector3.UnitZ));
        }

        [Test]
        public void LinesCanBeChangedWhileTheyReport()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            var events = new List<(LineEvents, int)>();
            line.EventHub.Connect(this).OnUpdated(type =>
            {
                events.Add((type, line.Points.Count));
                if (line.Points.Count < 5) line.AddPoints(line.Points.Count * 0.5f);
            });

            line.AddPoints(0.5f);
            Assert.That(events, Is.EqualTo(new[]
            {
                (LineEvents.Points, 3), (LineEvents.Points, 4), (LineEvents.Points, 5), (LineEvents.Settled, 5),
            }));
        }

        // Lifetime --------------------
        [Test]
        public void LinesEndWithTheirSegmentAndTheirParent()
        {
            var segment = new Segment(new Node(), new Node(Vector3.UnitX));
            var line = new Line(segment);
            var other = new Line(segment);
            var child = CreateLine(Vector3.Zero, Vector3.UnitY, other);
            var point = line.AddPoint(new Location(0.5f));

            line.Dispose();
            line.Dispose();
            Assert.That((line.IsDisposed, segment.IsDisposed, other.IsDisposed), Is.EqualTo((true, false, false)));
            Assert.That(point.IsDisposed, Is.True);
            Assert.That(line.Points, Is.Empty);
            Assert.DoesNotThrow(point.Dispose);
            Assert.Throws<ObjectDisposedException>(() => line.Divide(2));
            Assert.Throws<ObjectDisposedException>(() => line.AddPoint(new Location(0f)));
            Assert.Throws<ObjectDisposedException>(() => point.Location = default);

            segment.Dispose();
            Assert.That((other.IsDisposed, child.IsDisposed, child.Segment.IsDisposed), Is.EqualTo((true, true, false)));
            Assert.Throws<ArgumentException>(() => new Line(segment));
            Assert.Throws<ArgumentException>(
                () => new Line((IReadOnlySegment<Vector3, Quaternion>)child.Segment, other));
            Assert.Throws<ArgumentNullException>(() => new Line((IReadOnlySegment<Vector3, Quaternion>)null));
            Assert.Throws<ArgumentNullException>(() => new Line((IReadOnlySegment<Vector2, float>)null));
        }

        [Test]
        public void InvalidPointsAreRejected()
        {
            using var line = CreateLine(Vector3.Zero, Vector3.UnitX);
            var (end, point) = ((ActualPoint)line.Points[0], line.AddPoint(new Location(0.5f)));

            Assert.Throws<ArgumentOutOfRangeException>(() => line.Divide(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => line.AddPoint(new Location(float.NaN)));
            Assert.Throws<ArgumentOutOfRangeException>(() => point.Location = new Location(float.PositiveInfinity));
            Assert.Throws<InvalidOperationException>(() => end.Location = new Location(0.1f));
            Assert.Throws<InvalidOperationException>(() => end.Dispose());
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 0.5f, 1f }));
        }
    }
}
