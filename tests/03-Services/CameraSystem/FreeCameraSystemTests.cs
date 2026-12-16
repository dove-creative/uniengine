using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("CameraSystem")]
    public class FreeCameraSystemTests
    {
        private static readonly Viewport _square = new(Vector2.Zero, new Vector2(200, 200));
        private static readonly Vector2 _middle = new(100, 100);


        // Controls --------------------
        // Move and drag
        [Test]
        public void MoveFollowsTheScreenAxes([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            ICameraSystem controls = camera;
            controls.Move(new Vector2(2, 10));

            // Looking down by 30 degrees, up on the screen rises by the cosine and goes ahead by the sine.
            AssertVector(camera.View.Center, new Vector3(2, 10 * MathF.Sqrt(0.75f), 5));
            Assert.That(camera.View.Distance, Is.EqualTo(100));
        }

        [TestCase(false, 40), TestCase(false, 170), TestCase(true, 40), TestCase(true, 170)]
        public void DragKeepsTheColliderPointUnderThePointer(bool orthographic, float depth)
        {
            using var world = new SpatialFixture3D();
            var camera = Create(orthographic, world.Space);
            var start = new Vector2(150, 60);
            var held = Hit(world, camera, start, depth);
            var view = camera.View;
            camera.BeginDrag(start);
            world.Hits.Clear();
            foreach (var pointer in new[] { new Vector2(180, 90), new Vector2(-50, 350), new Vector2(20, 30) })
            {
                camera.Drag(pointer);
                AssertScreen(camera, held, pointer);

                // The center only slides along the plane that faces the camera.
                Assert.That(Vector3.Dot(camera.View.Center - view.Center, view.Direction), Is.Zero.Within(1e-3f));
            }

            camera.Drag(start);
            AssertVector(camera.View.Center, view.Center);
            camera.EndDrag();
            camera.Drag(Vector2.Zero);
            AssertVector(camera.View.Center, view.Center);
        }

        [Test]
        public void ADragWithoutAColliderHoldsThePointAsDeepAsTheCenter([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            var start = new Vector2(150, 60);
            var held = new CameraModel3D(camera.View).PointAt(start, 100).ToVector3();
            camera.BeginDrag(start);
            camera.Drag(new Vector2(30, 170));
            AssertScreen(camera, held, new Vector2(30, 170));

            // Dragging the middle by the whole height moves the center by the visible height.
            camera = Create(orthographic);
            var height = camera.VisibleSize.Y;
            camera.BeginDrag(_middle);
            camera.Drag(new Vector2(100, -100));
            AssertVector(camera.View.Center, camera.View.Up * height);
        }

        [Test]
        public void ADragNeedsAStartInsideTheViewport()
        {
            var camera = Create(false);
            var view = camera.View;
            camera.Drag(Vector2.Zero);
            camera.BeginDrag(new Vector2(200, 100));
            camera.Drag(_middle);
            Assert.That(camera.View, Is.EqualTo(view));
        }

        [Test]
        public void PerspectiveCannotDragAPointBehindTheCamera([Values] bool orthographic)
        {
            using var world = new SpatialFixture3D();
            var camera = Create(orthographic, world.Space);
            var held = Hit(world, camera, _middle, 50);
            camera.BeginDrag(_middle);
            camera.SetView(camera.View.With(center: camera.View.Direction * 80));
            var view = camera.View;
            camera.Drag(new Vector2(150, 100));
            if (orthographic) AssertScreen(camera, held, new Vector2(150, 100));
            else Assert.That(camera.View, Is.EqualTo(view));

            // Once it is in front again, the same drag goes on.
            camera.SetView(camera.View.With(center: Vector3.Zero));
            camera.Drag(new Vector2(150, 100));
            AssertScreen(camera, held, new Vector2(150, 100));
        }

        // Zoom
        [TestCase(false, 40), TestCase(false, 170), TestCase(true, 40), TestCase(true, 170)]
        public void ZoomKeepsTheColliderPointInPlace(bool orthographic, float depth)
        {
            using var world = new SpatialFixture3D();
            var camera = Create(orthographic, world.Space);
            var pointer = new Vector2(150, 60);
            var anchor = Hit(world, camera, pointer, depth);
            world.Hits.Insert(0, new SpatialRaycastHit<Vector3>(world.Second, Vector3.One, Vector3.UnitY, depth + 1));
            world.Hits.Add(world.Hits[0]);
            var (view, height) = (camera.View, camera.VisibleSize.Y);
            camera.Zoom(2, pointer);
            AssertScreen(camera, anchor, pointer);
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(height / 2).Within(1e-3f));
            AssertVector(camera.View.Center, (view.Center + anchor) / 2);

            // Perspective brings the camera closer; orthographic has no need to.
            Assert.That(camera.View.Distance, Is.EqualTo(orthographic ? 100 : 50).Within(1e-3f));
            camera.Zoom(0.5f, pointer);
            AssertVector(camera.View.Center, view.Center);
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(height).Within(1e-3f));
        }

        [Test]
        public void ZoomWithoutAColliderKeepsTheCenter([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            var height = camera.VisibleSize.Y;
            camera.Zoom(2, new Vector2(150, 60));
            camera.Zoom(2);
            camera.Zoom(2, new Vector2(500, 60));
            Assert.That(camera.View.Center, Is.EqualTo(Vector3.Zero));
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(height / 8).Within(1e-3f));
        }

        [Test]
        public void ZoomStopsAtTheLimitsWithoutDrifting([Values] bool orthographic)
        {
            using var world = new SpatialFixture3D();
            var camera = Create(orthographic, world.Space);
            var pointer = new Vector2(150, 60);
            var anchor = Hit(world, camera, pointer, 120);
            camera.SetVisibleHeightLimits(10, 300);
            foreach (var (factor, limit) in new[] { (3f, 10f), (0.3f, 300f) })
            {
                for (int i = 0; i < 10; i++) camera.Zoom(factor, pointer);
                Assert.That(camera.VisibleSize.Y, Is.EqualTo(limit).Within(1e-3f));
                AssertScreen(camera, anchor, pointer);
                var limited = camera.View;
                for (int i = 0; i < 100; i++) camera.Zoom(factor, pointer);
                Assert.That(camera.View, Is.EqualTo(limited));
            }
        }

        // The center is far behind what the pointer holds, and far from its own limit.
        [Test]
        public void PerspectiveZoomStopsBeforeTheAnchor([Values] bool limited)
        {
            using var world = new SpatialFixture3D();
            var camera = Create(false, world.Space);
            var pointer = new Vector2(150, 60);
            var anchor = Hit(world, camera, pointer, 30);
            if (limited) camera.SetVisibleHeightLimits(10, 300);

            // Without a limit, the anchor still stays within the visible depth, which starts at 1.
            for (int i = 0; i < 20; i++) camera.Zoom(1.5f, pointer);
            var depth = limited ? 5 : 1;
            Assert.That(new CameraModel3D(camera.View).DepthOf(new Point3(anchor)), Is.EqualTo(depth).Within(1e-3));
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(200f * depth / 30).Within(1e-2f));
            AssertScreen(camera, anchor, pointer);

            // A camera that is already closer stays until it goes back.
            camera.SetVisibleHeightLimits(limited ? 12 : 4, 300);
            var view = camera.View;
            camera.Zoom(2, pointer);
            Assert.That(camera.View, Is.EqualTo(view));
            camera.Zoom(0.5f, pointer);
            AssertScreen(camera, anchor, pointer);
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(view.VisibleSize.Y * 2).Within(1e-2f));
        }

        // Rotation
        [Test]
        public void RotationKeepsThePivotInPlace([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            var pivot = new Vector3(10, -5, 20);
            var (screen, depth) = Seen();
            var height = camera.VisibleSize.Y;
            foreach (var (yaw, pitch) in new[] { (40f, 0f), (0f, 25f), (-170f, -80f), (300f, 10f) })
            {
                camera.Rotate(yaw, pitch, pivot);
                AssertScreen(camera, pivot, screen);
                Assert.That(Seen().Depth, Is.EqualTo(depth).Within(1e-2));
                Assert.That(camera.View.Distance, Is.EqualTo(100));
                Assert.That(camera.VisibleSize.Y, Is.EqualTo(height));
            }

            (Vector2 Screen, double Depth) Seen()
            {
                var model = new CameraModel3D(camera.View);
                return (model.ToScreen(pivot), model.DepthOf(new Point3(pivot)));
            }
        }

        [Test]
        public void RotationStopsStraightDownAndUp([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            var pivot = new Vector3(10, -5, 20);
            var screen = new CameraModel3D(camera.View).ToScreen(pivot);

            // Only the 60 degrees that are left turn the center, too.
            camera.Rotate(0, 500, pivot);
            Assert.That(camera.View.Pitch, Is.EqualTo(90));
            AssertScreen(camera, pivot, screen);
            var down = camera.View;
            camera.Rotate(0, 500, pivot);
            AssertVector(camera.View.Center, down.Center);

            var center = camera.View.Center;
            camera.Rotate(90, -500);
            Assert.That((camera.View.Yaw, camera.View.Pitch), Is.EqualTo((90f, -90f)));
            Assert.That(camera.View.Center, Is.EqualTo(center));
        }

        [Test]
        public void RotationWithoutAPivotKeepsTheCenter([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            camera.Move(new Vector2(3, 4));
            var center = camera.View.Center;
            CameraSystem3D controls = camera;
            for (int i = 0; i < 100; i++) controls.Rotate(50, i % 2 == 0 ? 20 : -30);
            Assert.That(camera.View.Center, Is.EqualTo(center));
            Assert.That(camera.View.Yaw, Is.InRange(-180f, 180f));
        }

        // Limits --------------------
        // World bounds
        [Test]
        public void OnlyTheCenterStaysInsideTheBounds([Values] bool orthographic)
        {
            using var space = CreateSpace(new Vector3(-10, -20, -30), new Vector3(10, 20, 30));
            var camera = Create(orthographic, space);
            var view = camera.View;

            // The 3 units too far are taken back from the camera, too.
            camera.Move(new Vector2(13, 0));
            AssertVector(camera.View.Center, new Vector3(10, 0, 0));
            AssertVector(camera.View.Position - view.Position, new Vector3(10, 0, 0));
            camera.SetView(view.With(center: new Vector3(50, -50, 50)));
            Assert.That(camera.View, Is.EqualTo(view.With(center: new Vector3(10, -20, 30))));
            space.ClearBounds();
            camera.Move(new Vector2(40, 0));
            AssertVector(camera.View.Center, new Vector3(50, -20, 30));
        }

        [Test]
        public void ADragResumesWhenThePointerReturnsFromTheBounds([Values] bool orthographic)
        {
            using var space = CreateSpace(new Vector3(-10), new Vector3(10));
            var camera = Create(orthographic, space);
            camera.BeginDrag(_middle);
            camera.Drag(new Vector2(-900, 100));
            AssertVector(camera.View.Center, new Vector3(10, 0, 0));
            camera.Drag(new Vector2(95, 100));
            AssertScreen(camera, Vector3.Zero, new Vector2(95, 100));
        }

        [Test]
        public void UpdateFollowsBoundsThatChangedWithoutAControl()
        {
            using var space = new CollisionSpace3D();
            var camera = Create(false, space);
            camera.Move(new Vector2(50, 0));
            space.SetBounds(new SpatialBounds<Vector3>(new Vector3(-10), new Vector3(10)));
            AssertVector(camera.View.Center, new Vector3(50, 0, 0));
            camera.Update();
            AssertVector(camera.View.Center, new Vector3(10, 0, 0));
            var view = camera.View;
            camera.Update();
            Assert.That(camera.View, Is.SameAs(view));
        }

        // Control limits
        [Test]
        public void HeightLimitsHoldInBothProjections()
        {
            var camera = Create(false);
            camera.SetVisibleHeightLimits(20, 50);

            // Half of 90 degrees shows as much to each side as the distance is.
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(50).Within(1e-3f));
            Assert.That(camera.View.Distance, Is.EqualTo(25).Within(1e-3f));
            camera.SetView(camera.View.With(projection: CameraProjection.Orthographic(5)));
            Assert.That(camera.VisibleSize.Y, Is.EqualTo(20));
            Assert.That(camera.View.Distance, Is.EqualTo(25).Within(1e-3f));
            Assert.That(camera.View.Center, Is.EqualTo(Vector3.Zero));
            camera.SetView(camera.View.With(projection: CameraProjection.Perspective(90), distance: 1));
            Assert.That(camera.View.Distance, Is.EqualTo(10).Within(1e-3f));
        }

        // View --------------------
        // Viewport and queries
        [Test]
        public void ANewViewportKeepsTheVisibleHeight([Values] bool orthographic)
        {
            var camera = Create(orthographic);
            var height = camera.VisibleSize.Y;
            camera.SetViewport(new Viewport(new Vector2(50, 0), new Vector2(600, 300)));
            Assert.That(camera.VisibleSize, Is.EqualTo(new Vector2(height * 2, height)));
            Assert.That((camera.View.Center, camera.View.Distance), Is.EqualTo((Vector3.Zero, 100f)));
            Assert.That(camera.Project(new Vector2(20, 100)), Is.Null);
        }

        [Test]
        public void AnchorsUseTheFilterAndTheRayOfTheView([Values] bool orthographic)
        {
            using var world = new SpatialFixture3D();
            var camera = Create(orthographic, world.Space);
            var pointer = new Vector2(150, 60);
            var ray = camera.Project(pointer).Value;
            camera.AnchorFilter = new SpatialQueryFilter(1, false);
            camera.Zoom(1, pointer);
            Assert.That(world.QueryCount, Is.EqualTo(1));
            Assert.That(world.LastFilter, Is.EqualTo(camera.AnchorFilter));
            AssertVector(world.LastDirection, ray.Direction);
            camera.BeginDrag(pointer);
            Assert.That(world.QueryCount, Is.EqualTo(2));

            // Only the start of a drag looks for an anchor.
            camera.Drag(_middle);
            camera.Zoom(2);
            camera.Rotate(5, 5);
            Assert.That(world.QueryCount, Is.EqualTo(2));

            // A collider that the filter leaves out is not held.
            Hit(world, camera, pointer, 20);
            world.First.IsTrigger = true;
            var center = camera.View.Center;
            camera.Zoom(2, pointer);
            Assert.That(camera.View.Center, Is.EqualTo(center));
            camera.AnchorFilter = SpatialQueryFilter.Default;
            Hit(world, camera, pointer, 20);
            camera.Zoom(2, pointer);
            Assert.That(camera.View.Center, Is.Not.EqualTo(center));
        }

        [Test]
        public void ARayFollowsTheControlledView()
        {
            using var world = new SpatialFixture3D();
            var camera = Create(false, world.Space);
            Hit(world, camera, _middle, 50);
            world.Hits.Add(new SpatialRaycastHit<Vector3>(world.Second, Vector3.Zero, Vector3.UnitY, 100));
            var manager = world.Space.QueryManager;
            var ray = new Ray<Vector3>(manager, "mouse", Vector3.Zero, Vector3.UnitZ);
            var click = new SharedRaySelector<Vector3>(ray);
            Aim();
            AssertVector(world.LastDirection, camera.View.Direction);
            Assert.That(click.Select()[0], Is.SameAs(world.First));

            // The same view keeps the cycling order, even when it was made again.
            var view = camera.View;
            camera.SetView(view.With(center: view.Center));
            Assert.That(camera.View, Is.Not.SameAs(view));
            Aim();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            camera.Rotate(30, 10);
            Aim();
            AssertVector(world.LastDirection, camera.View.Direction);
            Assert.That(click.SelectNext()[0], Is.SameAs(world.First));

            void Aim()
            {
                (ray.Origin, ray.Direction, ray.MaxDistance) = camera.Project(_middle).Value;
                manager.Update();
            }
        }

        // Failures --------------------
        [Test]
        public void InvalidValuesKeepTheView()
        {
            var camera = Create(false);
            var view = camera.View;
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Rotate(float.NaN, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Rotate(0, float.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Rotate(1, 1, new Vector3(0, float.NaN, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Zoom(0));
            Assert.Throws<ArgumentException>(() => camera.SetVisibleHeightLimits(2, 1));
            Assert.Throws<ArgumentNullException>(() => camera.SetView(null));
            Assert.Throws<ArgumentNullException>(() => new FreeCameraSystem(null));
            Assert.That(camera.View, Is.SameAs(view));
        }

        [Test]
        public void ADisposedSpaceStopsTheControlsButKeepsTheView()
        {
            var space = CreateSpace(new Vector3(-10), new Vector3(10));
            var camera = Create(false, space);
            camera.BeginDrag(_middle);
            var view = camera.View;
            space.Dispose();
            foreach (var control in new Action[]
            {
                camera.Update,
                () => camera.Move(Vector2.One),
                () => camera.BeginDrag(_middle),
                () => camera.Drag(Vector2.Zero),
                () => camera.Zoom(2, _middle),
                () => camera.Rotate(1, 1),
                () => camera.Rotate(1, 1, Vector3.One),
                () => camera.SetVisibleHeightLimits(1, 2)
            })
            {
                Assert.Throws<ObjectDisposedException>(() => control());
            }

            Assert.DoesNotThrow(camera.EndDrag);
            Assert.That(camera.View, Is.SameAs(view));
            Assert.Throws<ObjectDisposedException>(() => Create(false, space));
        }

        private static FreeCameraSystem Create(bool orthographic, CollisionSpace<Vector3> space = null) =>
            new(new CameraView3D(
                Vector3.Zero, 0, 30, 100,
                orthographic ? CameraProjection.Orthographic(120) : CameraProjection.Perspective(90),
                _square, 1, 1000), space);

        private static CollisionSpace3D CreateSpace(Vector3 min, Vector3 max)
        {
            var space = new CollisionSpace3D();
            space.SetBounds(new SpatialBounds<Vector3>(min, max));
            return space;
        }

        // Lets the next queries hit the first collider at a depth under the screen position.
        private static Vector3 Hit(SpatialFixture3D world, FreeCameraSystem camera, Vector2 screen, float depth)
        {
            var point = new CameraModel3D(camera.View).PointAt(screen, depth).ToVector3();
            world.Hits.Clear();
            world.Hits.Add(new SpatialRaycastHit<Vector3>(world.First, point, Vector3.UnitY, depth));
            return point;
        }

        private static void AssertScreen(FreeCameraSystem camera, Vector3 point, Vector2 screen)
        {
            var actual = new CameraModel3D(camera.View).ToScreen(point);
            Assert.That(Vector2.Distance(actual, screen), Is.LessThan(1e-2f), $"{actual} instead of {screen}");
        }

        private static void AssertVector(Vector3 actual, Vector3 expected) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-3f), $"{actual} instead of {expected}");
    }
}
