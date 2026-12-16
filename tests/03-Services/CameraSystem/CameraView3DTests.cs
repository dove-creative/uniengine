using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("CameraSystem")]
    public class CameraView3DTests
    {
        private static readonly Viewport _wide = new(new Vector2(100, 50), new Vector2(400, 200));
        private static readonly CameraProjection _perspective = CameraProjection.Perspective(90);
        private static readonly CameraProjection _orthographic = CameraProjection.Orthographic(40);


        // Pose
        [TestCase(0, 0, /**/ 0, 0, 1, /**/ 1, 0, 0, /**/ 0, 1, 0)]
        [TestCase(90, 0, /**/ 1, 0, 0, /**/ 0, 0, -1, /**/ 0, 1, 0)]
        [TestCase(0, 90, /**/ 0, -1, 0, /**/ 1, 0, 0, /**/ 0, 0, 1)]
        [TestCase(90, 90, /**/ 0, -1, 0, /**/ 0, 0, -1, /**/ 1, 0, 0)]
        [TestCase(0, -90, /**/ 0, 1, 0, /**/ 1, 0, 0, /**/ 0, 0, -1)]
        public void AxesFollowTheAngles(
            float yaw, float pitch, float dx, float dy, float dz, float rx, float ry, float rz,
            float ux, float uy, float uz)
        {
            var view = Create(yaw, pitch, _perspective);
            AssertVector(view.Direction, new Vector3(dx, dy, dz));
            AssertVector(view.Right, new Vector3(rx, ry, rz));
            AssertVector(view.Up, new Vector3(ux, uy, uz));
            AssertVector(view.Position, new Vector3(1, 2, 3) - new Vector3(dx, dy, dz) * 20);
        }

        [TestCase(270, -90), TestCase(-450, -90), TestCase(725, 5), TestCase(30, 30)]
        public void YawStaysWithinHalfATurn(float yaw, float expected) =>
            Assert.That(Create(yaw, 0, _perspective).Yaw, Is.EqualTo(expected));

        // Projection
        [Test]
        public void OnlyPerspectiveMeasuresTheVisibleSizeFromTheDistance()
        {
            // Half of 90 degrees shows as much to each side as the depth is.
            AssertSize(Create(30, 40, _perspective), 80, 40);
            AssertSize(Create(30, 40, _perspective, 5), 20, 10);
            AssertSize(Create(30, 40, _orthographic), 80, 40);
            AssertSize(Create(30, 40, _orthographic, 5), 80, 40);
        }

        [Test]
        public void RaysCoverTheVisibleDepth([Values] bool orthographic)
        {
            var view = Create(25, 35, orthographic ? _orthographic : _perspective);
            var model = new CameraModel3D(view);
            foreach (var screen in new[] { new Vector2(300, 150), new Vector2(100, 50), new Vector2(480, 90) })
            {
                var ray = view.Project(screen).Value;
                var end = ray.Origin + ray.Direction * ray.MaxDistance;
                Assert.That(model.DepthOf(new Point3(ray.Origin)), Is.EqualTo(2).Within(1e-4));
                Assert.That(model.DepthOf(new Point3(end)), Is.EqualTo(100).Within(1e-3));
                AssertScreen(model.ToScreen(ray.Origin), screen);
                AssertScreen(model.ToScreen(end), screen);
                Assert.That(ray.Direction.Length(), Is.EqualTo(1).Within(1e-5));
                if (orthographic) AssertVector(ray.Direction, view.Direction);
            }

            Assert.That(view.Project(new Vector2(500, 150)), Is.Null);
            Assert.That(view.Project(new Vector2(99, 150)), Is.Null);
        }

        [Test]
        public void TheSameVisibleHeightKeepsTheSizeAcrossProjections()
        {
            var perspective = Create(25, 35, CameraProjection.Perspective(50));
            var orthographic = Create(25, 35, CameraProjection.Orthographic(perspective.VisibleSize.Y));
            var point = perspective.Center + perspective.Right * 3 - perspective.Up * 4;
            AssertScreen(
                new CameraModel3D(orthographic).ToScreen(point), new CameraModel3D(perspective).ToScreen(point));
        }

        // Values
        [Test]
        public void EqualValuesAreTheSameView()
        {
            var view = Create(25, 35, _perspective);
            Assert.That(view, Is.EqualTo(Create(385, 35, _perspective)));
            Assert.That(view.GetHashCode(), Is.EqualTo(Create(385, 35, _perspective).GetHashCode()));
            Assert.That(view, Is.Not.EqualTo(Create(26, 35, _perspective)));
            Assert.That(view, Is.Not.EqualTo(Create(25, 36, _perspective)));
            Assert.That(view, Is.Not.EqualTo(Create(25, 35, _perspective, 21)));
            Assert.That(view, Is.Not.EqualTo(Create(25, 35, CameraProjection.Perspective(80))));
            Assert.That(view, Is.Not.EqualTo(Create(25, 35, _orthographic)));
            Assert.That(view, Is.Not.EqualTo(Create(25, 35, _perspective, near: 3)));
            Assert.That(view, Is.Not.EqualTo(Create(25, 35, _perspective, far: 99)));
        }

        [Test]
        public void InvalidViewsCannotBeMade()
        {
            foreach (var angle in new[] { 0f, -1f, 180f, float.NaN })
                Assert.Throws<ArgumentOutOfRangeException>(() => CameraProjection.Perspective(angle));
            foreach (var height in new[] { 0f, -1f, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => CameraProjection.Orthographic(height));
            Assert.Throws<ArgumentException>(() => Create(0, 0, default));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(float.NaN, 0, _perspective));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0, 90.1f, _perspective));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0, -90.1f, _perspective));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0, float.NaN, _perspective));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0, 0, _perspective, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0, 0, _orthographic, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0, 0, _perspective, near: 0));
            Assert.Throws<ArgumentException>(() => Create(0, 0, _perspective, near: 5, far: 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0, 0, _perspective, far: float.PositiveInfinity));
            Assert.Throws<ArgumentException>(
                () => new CameraView3D(Vector3.Zero, 0, 0, 1, _perspective, default, 1, 2));
        }

        private static CameraView3D Create(
            float yaw, float pitch, CameraProjection projection, float distance = 20, float near = 2,
            float far = 100) =>
            new(new Vector3(1, 2, 3), yaw, pitch, distance, projection, _wide, near, far);

        private static void AssertVector(Vector3 actual, Vector3 expected) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-5f), $"{actual} instead of {expected}");

        private static void AssertScreen(Vector2 actual, Vector2 expected) =>
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(1e-2f), $"{actual} instead of {expected}");

        private static void AssertSize(CameraView3D view, float width, float height) =>
            Assert.That(Vector2.Distance(view.VisibleSize, new Vector2(width, height)), Is.LessThan(1e-4f));
    }
}
