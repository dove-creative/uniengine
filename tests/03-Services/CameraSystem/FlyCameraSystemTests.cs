using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    // The camera starts 50 above the ground, 100 away from its center, and looks down by 30 degrees.
    [TestFixture, Category("CameraSystem")]
    public class FlyCameraSystemTests
    {
        private static readonly Viewport _square = new(Vector2.Zero, new Vector2(200, 200));
        private static readonly Vector2 _middle = new(100, 100);

        // The horizon of the starting view is at 157.7, and the ground at 155 is farther than the far depth.
        private static readonly Vector2 _sky = new(100, 180);
        private static readonly Vector2 _tooFar = new(100, 155);


        // Controls --------------------
        // Move and drag
        [TestCase(0, 30, /**/ 2, 10), TestCase(90, 30, /**/ 10, -2), TestCase(90, 90, /**/ 10, -2)]
        public void MoveGoesAheadOverTheGround(float yaw, float pitch, float x, float z)
        {
            foreach (var orthographic in new[] { false, true })
            {
                var camera = Create(orthographic);
                camera.Rotate(yaw, pitch - 30);
                ICameraSystem controls = camera;
                controls.Move(new Vector2(2, 10));
                AssertVector(camera.View.Center, new Vector3(x, 0, z));
                Assert.That(camera.View.Distance, Is.EqualTo(100));
            }
        }

        [TestCase(false, 0), TestCase(false, 10), TestCase(true, 0), TestCase(true, 10)]
        public void DragKeepsThePointUnderThePointer(bool orthographic, float height)
        {
            using var world = new SpatialFixture3D();
            var camera = Create(orthographic, world.Space);
            var start = new Vector2(150, 60);

            // The ground needs no collider.
            var held = height == 0 ? PointAt(camera, start, 0) : Hit(world, camera, start, height);
            camera.BeginDrag(start);
            world.Hits.Clear();
            foreach (var pointer in new[] { new Vector2(180, 90), new Vector2(-50, 140), new Vector2(20, -60) })
            {
                camera.Drag(pointer);
                AssertScreen(camera, held, pointer);
                Assert.That(camera.View.Center.Y, Is.Zero);
                Assert.That(camera.View.Distance, Is.EqualTo(100));
            }

            camera.Drag(start);
            AssertVector(camera.View.Center, Vector3.Zero);
            camera.EndDrag();
            camera.Drag(_middle);
            AssertVector(camera.View.Center, Vector3.Zero);
        }

        [Test]
        public void OnlyPerspectiveHasAHorizon([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            var held = PointAt(camera, _middle, 0);
            camera.BeginDrag(_middle);
            var view = camera.View;
            foreach (var pointer in new[] { _sky, _tooFar })
            {
                camera.Drag(pointer);
                if (orthographic) AssertScreen(camera, held, pointer);
                else Assert.That(camera.View, Is.EqualTo(view));
            }

            // The same drag goes on below the horizon.
            camera.Drag(new Vector2(100, 120));
            AssertScreen(camera, held, new Vector2(100, 120));

            foreach (var start in new[] { _sky, _tooFar })
            {
                view = camera.View;
                camera.BeginDrag(start);
                camera.Drag(_middle);
                Assert.That(camera.View.Equals(view), Is.EqualTo(!orthographic));

                // Nothing to hold in the sky leaves the center as the anchor of a zoom.
                camera = Create(orthographic);
                camera.Zoom(2, start);
                Assert.That(camera.View.Center == Vector3.Zero, Is.EqualTo(!orthographic));
            }
        }

        // Zoom
        [TestCase(0, /**/ 25, 50), TestCase(10, /**/ 30, 60)]
        public void ZoomPutsTheCenterBackOnTheGround(float height, float cameraHeight, float distance)
        {
            foreach (var orthographic in new[] { false, true })
            {
                using var world = new SpatialFixture3D();
                var camera = Create(orthographic, world.Space);
                var pointer = new Vector2(130, 70);
                var anchor = Hit(world, camera, pointer, height);
                var visible = camera.VisibleSize.Y;
                camera.Zoom(2, pointer);
                AssertScreen(camera, anchor, pointer);
                Assert.That(camera.View.Center.Y, Is.Zero);
                Assert.That(camera.View.Distance, Is.EqualTo(orthographic ? 100 : distance).Within(1e-3f));
                Assert.That(camera.View.Position.Y, Is.EqualTo(orthographic ? 50 : cameraHeight).Within(1e-3f));
                Assert.That(camera.VisibleSize.Y,
                    Is.EqualTo(orthographic ? visible / 2 : visible * distance / 100).Within(1e-3f));

                camera.Zoom(0.5f, pointer);
                AssertVector(camera.View.Center, Vector3.Zero);
                Assert.That(camera.VisibleSize.Y, Is.EqualTo(visible).Within(1e-2f));
            }
        }

        [Test]
        public void ZoomStopsAtTheLimitsWithoutDrifting([Values] bool orthographic, [Values(0, 10)] float height)
        {
            using var world = new SpatialFixture3D();
            var camera = Create(orthographic, world.Space);
            var pointer = new Vector2(130, 70);
            var anchor = Hit(world, camera, pointer, height);

            // The anchor is nearer than the center, where perspective reaches the minimum first.
            camera.SetVisibleHeightLimits(50, 300);
            foreach (var (factor, limit) in new[] { (3f, 50f), (0.3f, 300f) })
            {
                for (int i = 0; i < 10; i++) camera.Zoom(factor, pointer);
                AssertLimit();
                var limited = camera.View;
                for (int i = 0; i < 100; i++) camera.Zoom(factor, pointer);
                AssertVector(camera.View.Center, limited.Center);
                AssertLimit();

                void AssertLimit()
                {
                    var shown = factor > 1f
                        ? new CameraModel3D(camera.View).HeightOf(new Point3(anchor)) : camera.VisibleSize.Y;
                    Assert.That(shown, Is.EqualTo(limit).Within(1e-3));
                    Assert.That(camera.VisibleSize.Y, Is.GreaterThan(limit - 1e-3f));
                    AssertScreen(camera, anchor, pointer);
                }
            }
        }

        [Test]
        public void PerspectiveZoomsToAPointAboveTheCamera()
        {
            using var world = new SpatialFixture3D();
            var camera = Create(false, world.Space);
            camera.SetVisibleHeightLimits(20, 1000);
            var anchor = Hit(world, camera, _sky, 60);

            // Coming closer raises the camera, and going back lowers it until the ground is as close as allowed.
            camera.Zoom(2, _sky);
            Assert.That(camera.View.Position.Y, Is.EqualTo(55).Within(1e-3f));
            AssertScreen(camera, anchor, _sky);
            camera.Zoom(0.5f, _sky);
            Assert.That(camera.View.Position.Y, Is.EqualTo(50).Within(1e-3f));
            for (int i = 0; i < 5; i++) camera.Zoom(0.1f, _sky);
            Assert.That(camera.View.Position.Y, Is.EqualTo(5).Within(1e-3f));
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(20).Within(1e-3f));
            AssertScreen(camera, anchor, _sky);
        }

        [Test]
        public void OrthographicAnchorsDoNotDependOnTheDistance()
        {
            // So low and wide that the rays at the bottom of the screen start below the ground.
            var pointer = new Vector2(150, 5);
            var views = new Vector3[2];
            foreach (var (index, distance) in new[] { (0, 1f), (1, 500f) })
            {
                var camera = Create(true);
                camera.SetView(camera.View.With(pitch: 15, distance: distance));
                var held = PointAt(camera, pointer, 0);
                camera.Zoom(2, pointer);
                AssertScreen(camera, held, pointer);
                camera.BeginDrag(pointer);
                camera.Drag(_middle);
                AssertScreen(camera, held, _middle);
                views[index] = camera.View.Center;
            }

            AssertVector(views[0], views[1]);
        }

        // Rotation
        [Test]
        public void RotationKeepsTheCenterWithinThePitchLimits([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            camera.Move(new Vector2(3, 4));
            var (center, height) = (camera.View.Center, camera.VisibleSize.Y);
            camera.Rotate(200, 500);
            Assert.That((camera.View.Yaw, camera.View.Pitch), Is.EqualTo((-160f, 90f)));
            camera.Rotate(0, -500);
            Assert.That(camera.View.Pitch, Is.EqualTo(camera.MinPitch));
            camera.SetPitchLimits(20, 60);
            Assert.That(camera.View.Pitch, Is.EqualTo(20));
            camera.Rotate(0, 500);
            Assert.That(camera.View.Pitch, Is.EqualTo(60));
            Assert.That(camera.View.Center, Is.EqualTo(center));
            Assert.That(camera.View.Distance, Is.EqualTo(100));
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(height));
        }

        // Ground --------------------
        [Test]
        public void TheCameraRisesWithTheGround([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            camera.Move(new Vector2(3, 4));
            var view = camera.View;
            camera.SetGroundHeight(7);
            Assert.That(camera.GroundHeight, Is.EqualTo(7));
            Assert.That(camera.View, Is.EqualTo(view.With(center: view.Center + new Vector3(0, 7, 0))));

            // Controls use the new height.
            var pointer = new Vector2(130, 70);
            var held = PointAt(camera, pointer, 7);
            camera.BeginDrag(pointer);
            camera.Drag(_middle);
            AssertScreen(camera, held, _middle);
            Assert.That(camera.View.Center.Y, Is.EqualTo(7));
        }

        [Test]
        public void AGivenViewKeepsItsPicture([Values] bool orthographic, [Values(-20, 30)] float height)
        {
            var camera = Create(orthographic);
            var source = camera.View.With(center: new Vector3(3, height, 4), yaw: 40);
            var point = new Vector3(10, 2, 30);
            camera.SetView(source);
            Assert.That(camera.View.Center.Y, Is.Zero);
            AssertScreen(camera, point, new CameraModel3D(source).ToScreen(point));
            if (orthographic)
            {
                Assert.That(camera.View.Distance, Is.EqualTo(100));
                Assert.That(camera.VisibleSize, Is.EqualTo(source.VisibleSize));
            }
            else
            {
                // Looking down by 30 degrees, the sight line is twice as long as the height it crosses.
                AssertVector(camera.View.Position, source.Position);
                Assert.That(camera.View.Distance, Is.EqualTo(100 + height * 2).Within(1e-3f));
            }
        }

        [Test]
        public void AGivenViewIsTiltedBeforeItsCenterIsFound()
        {
            var free = new FreeCameraSystem(Create(false).View.With(center: new Vector3(0, 30, 0)));
            free.Rotate(0, -100);
            var camera = Create(false);
            camera.SetPitchLimits(30, 60);
            camera.SetView(free.View);
            Assert.That(camera.View.Pitch, Is.EqualTo(30));

            // The 80 of the camera above the ground, after it was tilted around the given center.
            Assert.That(camera.View.Position.Y, Is.EqualTo(80).Within(1e-3f));
            Assert.That(camera.View.Distance, Is.EqualTo(160).Within(1e-3f));
        }

        [Test]
        public void ACameraBelowTheGroundIsRaised([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            var source = camera.View.With(center: new Vector3(3, -60, 4));
            camera.SetView(source);
            Assert.That(camera.View.Distance, Is.EqualTo(100));
            if (orthographic) AssertScreen(camera, Vector3.One, new CameraModel3D(source).ToScreen(Vector3.One));
            else Assert.That(camera.View, Is.EqualTo(source.With(center: new Vector3(3, 0, 4))));
        }

        // Limits --------------------
        [Test]
        public void TheBoundsLeaveTheGroundHeight([Values] bool orthographic)
        {
            using var space = new CollisionSpace3D();
            space.SetBounds(new SpatialBounds<Vector3>(new Vector3(-10, 5, -30), new Vector3(10, 50, 30)));
            var camera = Create(orthographic, space);
            var view = camera.View;
            Assert.That(view.Center, Is.EqualTo(Vector3.Zero));
            camera.Move(new Vector2(13, -40));
            Assert.That(camera.View, Is.EqualTo(view.With(center: new Vector3(10, 0, -30))));
            camera.SetGroundHeight(100);
            Assert.That(camera.View.Center, Is.EqualTo(new Vector3(10, 100, -30)));
        }

        [Test]
        public void AZoomAppliesTheBoundsLast([Values] bool orthographic)
        {
            using var world = new SpatialFixture3D();
            world.Space.SetBounds(new SpatialBounds<Vector3>(new Vector3(-1), new Vector3(1)));
            var camera = Create(orthographic, world.Space);
            var pointer = new Vector2(190, 70);
            Hit(world, camera, pointer, 10);
            camera.Zoom(2, pointer);
            Assert.That(camera.View.Center.X, Is.EqualTo(1));
            Assert.That(camera.View.Center.Y, Is.Zero);

            // The bounds do not take back the magnification.
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(orthographic ? 60 : 120).Within(1e-3f));
        }

        // Physics engine --------------------
        [Test, Category("SpatialSystemRapier")]
        public void ARealRoofIsHeld([Values] bool orthographic)
        {
            using var agency = new CollisionAgency3DRapier();
            using var space = new CollisionSpace3D();
            space.Connect(agency);
            space.CreateBoxCollider(
                new object(), new Vector3(20, 10, 20), new Transform3D(new Vector3(0, 5, 0), Quaternion.Identity));
            space.Update(0.02f);

            // The middle of the screen meets the roof at 10 before it would meet the ground.
            var roof = new Vector3(0, 10, -10 * MathF.Sqrt(3));
            var fly = Create(orthographic, space);
            fly.SetView(fly.View.With(center: new Vector3(0, 0, 10 * MathF.Sqrt(3))));
            var free = new FreeCameraSystem(fly.View, space);
            roof += fly.View.Center;
            foreach (var camera in new CameraSystem3D[] { fly, free })
            {
                camera.BeginDrag(_middle);
                camera.Drag(new Vector2(130, 70));
                AssertScreen(camera, roof, new Vector2(130, 70));
                camera.Drag(_middle);
                camera.EndDrag();
                camera.Zoom(2, _middle);
                AssertScreen(camera, roof, _middle);
            }

            Assert.That(fly.View.Center.Y, Is.Zero);
            Assert.That(free.View.Center.Y, Is.EqualTo(5).Within(1e-3f));
        }

        // The ground is still far away when the camera reaches a roof this high.
        [Test, Category("SpatialSystemRapier")]
        public void TheCameraStaysOutOfARealTower([Values] bool isFree, [Values] bool limited)
        {
            using var agency = new CollisionAgency3DRapier();
            using var space = new CollisionSpace3D();
            space.Connect(agency);
            space.CreateBoxCollider(
                new object(), new Vector3(20, 40, 20), new Transform3D(new Vector3(0, 20, 0), Quaternion.Identity));
            space.Update(0.02f);

            // The middle of the screen looks at the middle of the roof.
            var roof = new Vector3(0, 40, 0);
            var fly = Create(false, space);
            fly.SetView(fly.View.With(center: new Vector3(0, 0, 40 * MathF.Sqrt(3)), distance: 200));
            var camera = isFree ? new FreeCameraSystem(fly.View, space) : (CameraSystem3D)fly;
            if (limited) camera.SetVisibleHeightLimits(10, 1000);
            for (int i = 0; i < 100; i++) camera.Zoom(1.2f, _middle);
            AssertScreen(camera, roof, _middle);

            // Half of 90 degrees shows as much to each side as the depth, and the visible depth starts at 1.
            var depth = limited ? 5 : 1;
            Assert.That(Vector3.Distance(camera.View.Position, roof), Is.EqualTo(depth).Within(1e-2f));
            Assert.That(camera.View.Position.Y, Is.EqualTo(40 + depth / 2f).Within(1e-2f));
        }

        // Failures --------------------
        [Test]
        public void InvalidSettingsKeepTheView()
        {
            var camera = Create(false);
            camera.SetPitchLimits(20, 60);
            var view = camera.View;
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.SetPitchLimits(0, 50));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.SetPitchLimits(20, 90.1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.SetPitchLimits(float.NaN, 50));
            Assert.Throws<ArgumentException>(() => camera.SetPitchLimits(50, 40));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.SetGroundHeight(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new FlyCameraSystem(view, null, float.PositiveInfinity));
            Assert.Throws<ArgumentNullException>(() => new FlyCameraSystem(null));
            Assert.That((camera.MinPitch, camera.MaxPitch, camera.GroundHeight), Is.EqualTo((20f, 60f, 0f)));
            Assert.That(camera.View, Is.SameAs(view));
        }

        [Test]
        public void ADisposedSpaceStopsTheSettings()
        {
            var space = new CollisionSpace3D();
            var camera = Create(false, space);
            var view = camera.View;
            space.Dispose();
            Assert.Throws<ObjectDisposedException>(() => camera.SetGroundHeight(5));
            Assert.Throws<ObjectDisposedException>(() => camera.SetPitchLimits(40, 50));
            Assert.Throws<ObjectDisposedException>(() => camera.Rotate(1, 1));
            Assert.Throws<ObjectDisposedException>(() => camera.Zoom(2, _middle));
            Assert.That((camera.MinPitch, camera.MaxPitch, camera.GroundHeight), Is.EqualTo((10f, 90f, 0f)));
            Assert.That(camera.View, Is.SameAs(view));
        }

        private static FlyCameraSystem Create(bool orthographic, CollisionSpace<Vector3> space = null) =>
            new(new CameraView3D(
                Vector3.Zero, 0, 30, 100,
                orthographic ? CameraProjection.Orthographic(120) : CameraProjection.Perspective(90),
                _square, 1, 1000), space);

        // Point that appears at the screen position, at a height.
        private static Vector3 PointAt(CameraSystem3D camera, Vector2 screen, float height)
        {
            var model = new CameraModel3D(camera.View);
            return model.Slide(new Point3(0, height, 0), model.Right, model.Ahead, screen).ToVector3();
        }

        // Lets the next queries hit the first collider at a height under the screen position.
        private static Vector3 Hit(SpatialFixture3D world, CameraSystem3D camera, Vector2 screen, float height)
        {
            var point = PointAt(camera, screen, height);
            world.Hits.Clear();
            world.Hits.Add(new SpatialRaycastHit<Vector3>(world.First, point, Vector3.UnitY, 1));
            return point;
        }

        private static void AssertScreen(CameraSystem3D camera, Vector3 point, Vector2 screen)
        {
            var actual = new CameraModel3D(camera.View).ToScreen(point);
            Assert.That(Vector2.Distance(actual, screen), Is.LessThan(1e-2f), $"{actual} instead of {screen}");
        }

        private static void AssertVector(Vector3 actual, Vector3 expected) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-3f), $"{actual} instead of {expected}");
    }
}
