using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class AxisTests
    {
        // Marks --------------------
        [Test]
        public void CellsKeepTheirNumberWhenTheAxisGrows()
        {
            var (from, to) = (new Node(), new Node(new Vector3(4f, 0f, 0f)));
            using var axis = new Axis(new LinearSegment(from, to)) { Marks = Marks.Cells(4) };
            Assert.That(GetMarks(axis), Is.EqualTo(new[] { 0f, 1f, 2f, 3f, 4f }));

            to.Position = new Vector3(8f, 0f, 0f);
            Assert.That(GetMarks(axis), Is.EqualTo(new[] { 0f, 2f, 4f, 6f, 8f }));
        }

        [TestCase(4f, 4), TestCase(6f, 6), TestCase(6.4f, 6), TestCase(6.6f, 7), TestCase(0.3f, 1)]
        public void SpacingChangesTheNumberWhenTheAxisGrows(float length, int cells)
        {
            var (from, to) = (new Node(), new Node(new Vector3(4f, 0f, 0f)));
            using var axis = new Axis(new LinearSegment(from, to)) { Marks = Marks.Spacing(1f) };

            to.Position = new Vector3(length, 0f, 0f);
            Assert.That(GetMarks(axis), Is.EqualTo(
                Enumerable.Range(0, cells + 1).Select(i => length * i / cells)).Within(1e-5f));
        }

        [Test]
        public void FixedMarksKeepTheirLocations()
        {
            var (from, to) = (new Node(), new Node(new Vector3(0f, 4f, 0f)));
            using var axis = new Axis(new LinearSegment(from, to))
            {
                Marks = Marks.At(
                    new Location(0.5f, isForward: false), new Location(1f), new Location(0.5f, DistanceType.Rate)),
            };
            Assert.That(GetMarks(axis), Is.EqualTo(new[] { 0f, 1f, 2f, 3.5f, 4f }));

            to.Position = new Vector3(0f, 6f, 0f);
            Assert.That(GetMarks(axis), Is.EqualTo(new[] { 0f, 1f, 3f, 5.5f, 6f }));

            // Marks outside of a short axis are only left out for the time.
            to.Position = new Vector3(0f, 0.8f, 0f);
            Assert.That(GetMarks(axis), Is.EqualTo(new[] { 0f, 0.3f, 0.4f, 0.8f }).Within(1e-5f));
            to.Position = new Vector3(0f, 4f, 0f);
            Assert.That(GetMarks(axis), Is.EqualTo(new[] { 0f, 1f, 2f, 3.5f, 4f }));
        }

        [Test]
        public void MarksAtTheSamePlaceAreOne()
        {
            using var axis = CreateAxis(Vector3.Zero, new Vector3(4f, 0f, 0f));
            axis.Marks = Marks.At(
                new Location(0f), new Location(2f), new Location(2.00001f), new Location(4f), new Location(3.99995f));

            Assert.That(GetMarks(axis), Is.EqualTo(new[] { 0f, 2f, 4f }));
        }

        [Test]
        public void InvalidMarksAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Marks.Cells(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Marks.Spacing(0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Marks.Spacing(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => Marks.Spacing(float.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => Marks.At(new Location(float.NaN)));
            Assert.Throws<ArgumentNullException>(() => Marks.At(null));
        }

        // Paths --------------------
        [Test]
        public void MarksGoAroundCorners()
        {
            using var axis = CreateAxis(Vector3.Zero, new Vector3(3f, 0f, 0f), new Vector3(3f, 0f, 3f));
            axis.Marks = Marks.Cells(4);

            Assert.That(axis.Points.Select(point => (point.Position, point.Distance, point.IsMark, point.IsCorner)),
                Is.EqualTo(new[]
                {
                    (Vector3.Zero, 0f, true, false),
                    (new Vector3(1.5f, 0f, 0f), 1.5f, true, false),
                    (new Vector3(3f, 0f, 0f), 3f, true, true),
                    (new Vector3(3f, 0f, 1.5f), 4.5f, true, false),
                    (new Vector3(3f, 0f, 3f), 6f, true, false),
                }));
        }

        [Test]
        public void OnlyRealCornersAreCorners()
        {
            var middle = new Node(new Vector3(2f, 0f, 0f));
            using var axis = CreateAxis(new Node(), middle, new Node(new Vector3(5f, 0f, 0f)));
            Assert.That(axis.Points.Select(point => point.Distance), Is.EqualTo(new[] { 0f, 5f }));

            middle.Position = new Vector3(2f, 1f, 0f);
            Assert.That(axis.Points.Count(point => point.IsCorner), Is.EqualTo(1));
            Assert.That(axis.Points.Count(point => point.IsMark), Is.EqualTo(2));
        }

        [Test]
        public void RoutesAreFollowedInTheirOwnDirection()
        {
            var nodes = new[] { new Node(), new Node(new Vector3(2f, 0f, 0f)), new Node(new Vector3(2f, 0f, 1f)) };
            var inner = new Route<Vector3, Quaternion>();
            // The second segment was drawn the other way round.
            inner.Append(new SegmentView(new LinearSegment(nodes[0], nodes[1]), true));
            inner.Append(new SegmentView(new LinearSegment(nodes[2], nodes[1]), false));
            var outer = new Route<Vector3, Quaternion>();
            outer.Append(new SegmentView(inner, false));

            using var forward = new Axis(inner);
            using var backward = new Axis(outer);
            var expected = nodes.Select(node => node.Position).ToArray();
            Assert.That(forward.Points.Select(point => point.Position), Is.EqualTo(expected));
            Assert.That(backward.Points.Select(point => point.Position), Is.EqualTo(expected.Reverse()));
        }

        [Test]
        public void RoutesCanGrowAndShrink()
        {
            var corner = new Node(new Vector3(2f, 0f, 0f));
            var route = new Route<Vector3, Quaternion>();
            using var axis = new Axis(route);
            Assert.That(axis.Points, Is.Empty);
            Assert.That(axis.Length, Is.Zero);

            route.Append(new SegmentView(new LinearSegment(new Node(), corner), true));
            Assert.That(axis.Length, Is.EqualTo(2f));

            var second = new LinearSegment(corner, new Node(new Vector3(2f, 3f, 0f)));
            route.Append(new SegmentView(second, true));
            Assert.That(axis.Length, Is.EqualTo(5f));

            route.Remove(second);
            Assert.That(axis.Length, Is.EqualTo(2f));
        }

        [Test]
        public void PathsWithoutLengthHaveNoPoints()
        {
            var to = new Node();
            using var axis = new Axis(new LinearSegment(new Node(), to)) { Marks = Marks.Cells(3) };
            Assert.That(axis.Points, Is.Empty);

            to.Position = new Vector3(3f, 0f, 0f);
            Assert.That(GetMarks(axis).Count(), Is.EqualTo(4));

            to.Position = Vector3.Zero;
            Assert.That(axis.Points, Is.Empty);
        }

        // Events --------------------
        [Test]
        public void EachMoveIsReportedOnce()
        {
            var corner = new Node(new Vector3(2f, 0f, 0f));
            using var axis = CreateAxis(new Node(), corner, new Node(new Vector3(2f, 0f, 2f)));
            var (shapes, styles) = (0, 0);
            axis.EventHub.Connect(this)
                .OnUpdatedWhen(AxisEvents.Shape, () => shapes++).OnUpdatedWhen(AxisEvents.Style, () => styles++);

            corner.Position = new Vector3(3f, 0f, 0f);
            Assert.That((shapes, styles), Is.EqualTo((1, 0)));

            axis.Marks = Marks.Cells(2);
            Assert.That((shapes, styles), Is.EqualTo((2, 0)));

            axis.Section = Section.Rectangle(0.1f, 0.1f);
            axis.Corner = Corner.Block();
            axis.Material = 2;
            axis.Material = 2;
            Assert.That((shapes, styles), Is.EqualTo((2, 3)));
        }

        // Lifetime --------------------
        [Test]
        public void AxesEndWithTheirPathOnly()
        {
            var path = new LinearSegment(new Node(), new Node(Vector3.UnitX));
            var axis = new Axis(path);
            var other = new Axis(path);

            axis.Dispose();
            axis.Dispose();
            Assert.That((axis.IsDisposed, path.IsDisposed, other.IsDisposed), Is.EqualTo((true, false, false)));
            Assert.Throws<ObjectDisposedException>(() => axis.Marks = Marks.Cells(2));
            Assert.Throws<ObjectDisposedException>(() => axis.Section = null);

            path.Dispose();
            Assert.That(other.IsDisposed, Is.True);
            Assert.Throws<ArgumentException>(() => new Axis(path));
            Assert.Throws<ArgumentNullException>(() => new Axis(null));
        }

        [Test]
        public void InvalidSettingsAreRejected()
        {
            using var axis = CreateAxis(Vector3.Zero, Vector3.UnitX);

            Assert.Throws<ArgumentNullException>(() => axis.Marks = null);
            Assert.Throws<ArgumentNullException>(() => axis.Corner = null);
            Assert.Throws<ArgumentOutOfRangeException>(() => axis.Material = -1);
            Assert.Throws<ArgumentOutOfRangeException>(() => Corner.Block(-0.1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Corner.Block(float.NaN));
        }
    }
}
