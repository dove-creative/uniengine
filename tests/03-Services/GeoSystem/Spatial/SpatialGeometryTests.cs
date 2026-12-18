using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using NUnit.Framework;
using Spatial = BlackThunder.GeoSystem.Geometry.Spatial;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemSpatial")]
    public class SpatialGeometryTests
    {
        private const float Tolerance = 0.0001f;

        // Queries --------------------
        // Positions
        [TestCase(true, LocationKind.Distance, 3f, 3f)]
        [TestCase(false, LocationKind.Distance, 3f, 11f)]
        [TestCase(true, LocationKind.Rate, 0.25f, 3.5f)]
        [TestCase(false, LocationKind.Rate, 0.25f, 10.5f)]
        public void PositionsFollowDistanceAndDirection(
            bool forward, LocationKind kind, float distance, float expected)
        {
            using var from = new Spatial.Node(new Vector3(1f, 2f, 3f));
            using var to = new Spatial.Node(new Vector3(5f, 8f, 15f));
            using var segment = new Spatial.LinearSegment(from, to);
            Assert.That(segment.Length, Is.EqualTo(14f));

            Assert.That(segment.TryGetPosition(new Location(distance, kind, forward), out var position), Is.True);
            AssertNear(position, from.Position + new Vector3(4f, 6f, 12f) * (expected / 14f));
        }

        [Test]
        public void LocationsAreFoundFromPositionsInBothDirections()
        {
            using var from = new Spatial.Node(Vector3.Zero);
            using var to = new Spatial.Node(new Vector3(0f, 10f, 0f));
            using var segment = new Spatial.LinearSegment(from, to);

            Assert.That(segment.TryGetLocation(new Vector3(0f, 2f, 0f), out var location), Is.True);
            Assert.That(location, Is.EqualTo(new Location(2f)));
            Assert.That(segment.TryGetLocation(
                new Vector3(0f, 2f, 0f), out location, isForward: false, LocationKind.Rate), Is.True);
            Assert.That(location, Is.EqualTo(new Location(0.8f, LocationKind.Rate, false)));

            Assert.That(segment.TryGetLocation(new Vector3(0.1f, 2f, 0f), out _), Is.False);
            Assert.That(segment.TryGetLocation(
                new Vector3(0.5f, 1f, 0f), 2f, 8f, out location, out var errorSquared, epsilon: 2f), Is.True);
            Assert.That(location, Is.EqualTo(new Location(2f)));
            Assert.That(errorSquared, Is.EqualTo(1.25d).Within(Tolerance));
            Assert.That(segment.TryGetLocation(new Vector3(float.NaN, 0f, 0f), out _), Is.False);
        }

        [Test]
        public void InvalidShapesAndInputsFailWithoutChange()
        {
            using var from = new Spatial.Node();
            using var to = new Spatial.Node(Vector3.UnitZ);
            using var segment = new Spatial.LinearSegment(from, to);
            Assert.That(segment.TryGetPosition(new Location(1.1f), out var position), Is.False);
            Assert.That(position, Is.EqualTo(Vector3.Zero));
            Assert.Throws<ArgumentOutOfRangeException>(() => to.Position = new Vector3(0f, float.NaN, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => segment.Up = Vector3.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => segment.Up = new Vector3(float.PositiveInfinity, 0f, 0f));
            Assert.That(to.Position, Is.EqualTo(Vector3.UnitZ));
            Assert.That(segment.Up, Is.EqualTo(Vector3.UnitY));

            to.Position = Vector3.Zero;
            Assert.That(segment.TryGetTransform(default, out _), Is.False);
            to.Position = Vector3.UnitX;
            Assert.That(segment.TryGetTransform(default, out _), Is.True);
            segment.DisconnectNode(to);
            Assert.That(segment.Length, Is.Zero);
            Assert.That(segment.TryGetPosition(default, out _), Is.False);
            segment.Dispose();
            Assert.Throws<ObjectDisposedException>(() => segment.TryGetPosition(default, out _));
            Assert.Throws<ObjectDisposedException>(() => segment.Up = Vector3.UnitX);
        }

        // Rotations
        [TestCase(1f, 0f, 0f, 0f, 1f, 0f)]
        [TestCase(0f, 0f, 1f, 0f, 1f, 0f)]
        [TestCase(-1f, 0f, 0f, 0f, 1f, 0f)]
        [TestCase(1f, 1f, 0f, -0.70710678f, 0.70710678f, 0f)]
        [TestCase(0f, 1f, 0f, 0f, 0f, 1f)]
        [TestCase(0f, -1f, 0f, 0f, 0f, 1f)]
        public void RotationFacesAlongTheLineAndKeepsUp(float x, float y, float z, float upX, float upY, float upZ)
        {
            var direction = Vector3.Normalize(new Vector3(x, y, z));
            using var from = new Spatial.Node(Vector3.One);
            using var to = new Spatial.Node(Vector3.One + direction * 4f);
            using var segment = new Spatial.LinearSegment(from, to);

            Assert.That(segment.TryGetTransform(new Location(1f), out var pose), Is.True);
            AssertNear(Vector3.Transform(Vector3.UnitX, pose.Rotation), direction);
            AssertNear(Vector3.Transform(Vector3.UnitY, pose.Rotation), new Vector3(upX, upY, upZ));

            Assert.That(segment.TryGetTransform(new Location(1f, isForward: false), out pose), Is.True);
            AssertNear(Vector3.Transform(Vector3.UnitX, pose.Rotation), -direction);
            AssertNear(Vector3.Transform(Vector3.UnitY, pose.Rotation), new Vector3(upX, upY, upZ));
        }

        [Test]
        public void UpTurnsTheRotationAroundTheLine()
        {
            using var from = new Spatial.Node();
            using var to = new Spatial.Node(Vector3.UnitX);
            using var segment = new Spatial.LinearSegment(from, to);
            var updates = 0;
            segment.EventHub.Connect(this).OnUpdated(_ => updates++);

            segment.Up = new Vector3(3f, 0f, -2f);
            segment.Up = new Vector3(3f, 0f, -2f);
            Assert.That(updates, Is.EqualTo(1));
            Assert.That(segment.TryGetTransform(default, out var pose), Is.True);
            AssertNear(Vector3.Transform(Vector3.UnitY, pose.Rotation), -Vector3.UnitZ);

            // Neither Up nor the axis that replaces it can decide here.
            segment.Up = Vector3.UnitZ;
            to.Position = Vector3.UnitZ;
            Assert.That(segment.TryGetTransform(default, out pose), Is.True);
            AssertNear(Vector3.Transform(Vector3.UnitX, pose.Rotation), Vector3.UnitZ);
            AssertNear(Vector3.Transform(Vector3.UnitY, pose.Rotation), Vector3.UnitY);
        }

        // Routes --------------------
        [Test]
        public void RouteAndPinFollowABentPath()
        {
            using var start = new Spatial.Node();
            using var corner = new Spatial.Node(new Vector3(4f, 0f, 0f));
            using var end = new Spatial.Node(new Vector3(4f, 0f, 3f));
            using var first = new Spatial.LinearSegment(start, corner);
            using var second = new Spatial.LinearSegment(end, corner);
            using var route = new Route<Vector3, Quaternion>();
            route.ConnectNode(ConnectionSide.From, start);
            route.ConnectNode(ConnectionSide.To, end);
            using var pin = new SegmentPin<Vector3, Quaternion>(route, new Location(1f, isForward: false));

            Assert.That(route.Length, Is.EqualTo(7f));
            Assert.That(route.Views.Select(view => view.IsForward), Is.EqualTo(new[] { true, false }));
            AssertNear(pin.Position, new Vector3(4f, 0f, 2f));
            Assert.That(route.TryGetTransform(new Location(6f), out _, out var rotation), Is.True);
            AssertNear(Vector3.Transform(Vector3.UnitX, rotation), Vector3.UnitZ);

            corner.Position = new Vector3(0f, 4f, 0f);
            end.Position = new Vector3(0f, 4f, 5f);
            Assert.That(route.Length, Is.EqualTo(9f));
            AssertNear(pin.Position, new Vector3(0f, 4f, 4f));

            second.Dispose();
            Assert.That(route.IsDisposed && pin.IsDisposed, Is.True);
            Assert.That(start.IsDisposed || corner.IsDisposed || end.IsDisposed, Is.False);
        }

        // Random edits must lead to the same answers as a segment that is created where the edits ended.
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [Category("RandomContinuous")]
        public void EditedSegmentAnswersLikeANewOne(int seed)
        {
            var random = new Random(seed);
            using var from = new Spatial.Node();
            using var to = new Spatial.Node(Vector3.UnitX);
            using var segment = new Spatial.LinearSegment(from, to);

            for (int i = 0; i < 100; i++)
            {
                switch (random.Next(4))
                {
                    case 0: from.Position = Next(); break;
                    case 1: to.Position = Next(); break;
                    case 2: segment.Up = Next() + Vector3.UnitY * 7f; break;
                    case 3: to.Position = from.Position + Vector3.UnitY * random.Next(-3, 4); break;
                }

                using var expected = new Spatial.LinearSegment(from, to) { Up = segment.Up };
                var location = new Location((float)random.NextDouble(), LocationKind.Rate, random.Next(2) == 0);
                var success = expected.TryGetTransform(location, out var pose);
                Assert.That(segment.TryGetTransform(location, out var actual), Is.EqualTo(success));
                Assert.That(actual, Is.EqualTo(pose));
                Assert.That(success, Is.EqualTo(from.Position != to.Position));
                if (!success) continue;

                var direction = Vector3.Normalize(to.Position - from.Position) * (location.IsForward ? 1f : -1f);
                AssertNear(Vector3.Transform(Vector3.UnitX, pose.Rotation), direction);
                Assert.That(segment.TryGetLocation(pose.Position, out var found, epsilon: 0.001f), Is.True);
                Assert.That(found.ToDistance(segment.Length),
                    Is.EqualTo(location.ToDistance(segment.Length)).Within(0.001f));
            }

            Vector3 Next() => new(random.Next(-3, 4), random.Next(-3, 4), random.Next(-3, 4));
        }

        private static void AssertNear(Vector3 actual, Vector3 expected) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(Tolerance), $"{actual} is not {expected}");
    }
}
