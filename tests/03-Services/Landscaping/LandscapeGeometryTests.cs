using System;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Landscaping;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("Landscaping")]
    public class LandscapeGeometryTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ConcavePolygonSamplesOnlyItsInteriorWithUniformAreaWeights(bool reverse)
        {
            var points = new[]
            {
                new Vector2(0, 0), new Vector2(3, 0), new Vector2(3, 1),
                new Vector2(1, 1), new Vector2(1, 3), new Vector2(0, 3),
            };
            if (reverse) Array.Reverse(points);
            Assert.That(new LandscapeGeometry2D().TryCreatePolygon(points, out var polygon), Is.True);
            Assert.That(polygon.Area, Is.EqualTo(5).Within(1e-8));
            var random = new Random(1234);
            var bottom = 0;
            var sum = Vector2.Zero;
            for (var index = 0; index < 10000; index++)
            {
                var point = polygon.Sample(random.NextDouble(), random.NextDouble(), random.NextDouble());
                Assert.That(point.X, Is.InRange(0f, 3f));
                Assert.That(point.Y, Is.InRange(0f, 3f));
                Assert.That(point.X <= 1 || point.Y <= 1, Is.True);
                if (point.Y <= 1) bottom++;
                sum += point;
            }

            Assert.That(bottom / 10000d, Is.EqualTo(0.6).Within(0.025));
            Assert.That(sum.X / 10000, Is.EqualTo(1.1).Within(0.04));
            Assert.That(sum.Y / 10000, Is.EqualTo(1.1).Within(0.04));
        }

        [Test]
        public void TiltedPolygonUsesItsWorldAreaAndSamplesItsPlane()
        {
            var points = new[]
            {
                new Vector3(2, 3, 4), new Vector3(4, 3, 6),
                new Vector3(4, 5, 6), new Vector3(2, 5, 4),
            };
            Assert.That(new LandscapeGeometry3D().TryCreatePolygon(points, out var polygon), Is.True);
            Assert.That(polygon.Area, Is.EqualTo(4 * Math.Sqrt(2)).Within(1e-6));
            for (var index = 0; index < 100; index++)
            {
                var point = polygon.Sample(index / 100d, 0.3, 0.7);
                Assert.That(point.Z - point.X, Is.EqualTo(2).Within(1e-5));
                Assert.That(point.X, Is.InRange(2f, 4f));
                Assert.That(point.Y, Is.InRange(3f, 5f));
            }
        }

        [Test]
        public void NonPlanarOutlineIsRejected()
        {
            var points = new[] { Vector3.Zero, Vector3.UnitX, Vector3.One, Vector3.UnitY };
            Assert.That(new LandscapeGeometry3D().TryCreatePolygon(points, out _), Is.False);
        }

        [Test]
        public void InvalidOutlinesAreRejectedWithoutTriangulationLoops()
        {
            var geometry = new LandscapeGeometry2D();
            Assert.That(geometry.TryCreatePolygon(Array.Empty<Vector2>(), out _), Is.False);
            Assert.That(geometry.TryCreatePolygon(new[] { Vector2.Zero, Vector2.One }, out _), Is.False);
            Assert.That(
                geometry.TryCreatePolygon(new[] { Vector2.Zero, Vector2.One, Vector2.One * 2 }, out _),
                Is.False);
            Assert.That(geometry.TryCreatePolygon(new[]
                { Vector2.Zero, new Vector2(2, 2), new Vector2(0, 2), new Vector2(2, 0) }, out _), Is.False);
            Assert.That(geometry.TryCreatePolygon(new[]
                { Vector2.Zero, Vector2.UnitX, Vector2.Zero, Vector2.UnitY }, out _), Is.False);
        }

        [TestCase(0.0001f)]
        [TestCase(1f)]
        [TestCase(10000f)]
        public void CollinearVerticesAndClosingPointPreserveAreaAtDifferentScales(float scale)
        {
            var points = new[]
            {
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(2, 0),
                new Vector2(2, 2), new Vector2(0, 2), new Vector2(0, 0),
            }.Select(point => point * scale).ToArray();
            Assert.That(new LandscapeGeometry2D().TryCreatePolygon(points, out var polygon), Is.True);
            Assert.That(polygon.Area / ((double)scale * scale), Is.EqualTo(4).Within(1e-6));
        }
    }
}
