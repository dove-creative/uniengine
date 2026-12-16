using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("CameraSystem")]
    public class MapCameraSystemTests
    {
        private static readonly Viewport _square = new(Vector2.Zero, new Vector2(200, 200));
        private static readonly Vector2 _middle = new(100, 100);


        // Controls --------------------
        // Move and drag
        [Test]
        public void MoveAddsTheAmountToTheCenter()
        {
            var camera = Create();
            ICameraSystem controls = camera;
            controls.Move(new Vector2(3, -2));
            AssertView(camera, new Vector2(53, 48), 40);
        }

        [Test]
        public void DragKeepsTheGrippedPointUnderThePointer()
        {
            var camera = Create();
            var start = new Vector2(150, 100);
            var held = PointAt(camera, start);
            camera.BeginDrag(start);
            camera.Drag(new Vector2(180, 60));

            // The pointer moved right and down, so the center moves left and up.
            AssertView(camera, new Vector2(44, 58), 40);
            AssertPoint(PointAt(camera, new Vector2(180, 60)), held);

            // Outside the viewport the drag goes on.
            camera.Drag(new Vector2(350, 100));
            AssertView(camera, new Vector2(10, 50), 40);
            camera.EndDrag();
            camera.Drag(start);
            AssertView(camera, new Vector2(10, 50), 40);
        }

        [Test]
        public void DragNeedsAStartInsideTheViewport()
        {
            var camera = Create();
            camera.Drag(Vector2.Zero);
            camera.EndDrag();
            camera.BeginDrag(new Vector2(200, 100));
            camera.Drag(_middle);
            AssertView(camera, new Vector2(50, 50), 40);

            // A failed restart also ends the drag before it.
            camera.BeginDrag(_middle);
            camera.BeginDrag(new Vector2(-1, 100));
            camera.Drag(Vector2.Zero);
            AssertView(camera, new Vector2(50, 50), 40);
        }

        [Test]
        public void BeginningAgainGripsTheNewPosition()
        {
            var camera = Create();
            camera.BeginDrag(_middle);
            camera.BeginDrag(new Vector2(150, 100));
            camera.Drag(new Vector2(150, 100));
            AssertView(camera, new Vector2(50, 50), 40);
        }

        [Test]
        public void OtherControlsDuringADragAreFollowedByTheGrippedPoint()
        {
            var camera = Create();
            var pointer = new Vector2(150, 100);
            var held = PointAt(camera, pointer);
            camera.BeginDrag(pointer);
            camera.Move(new Vector2(20, 5));
            AssertView(camera, new Vector2(70, 55), 40);
            camera.Zoom(2);
            camera.Drag(pointer);
            AssertPoint(PointAt(camera, pointer), held);
            Assert.That(camera.View.Height, Is.EqualTo(20));
        }

        // Zoom
        [Test]
        public void ZoomKeepsTheAnchorInPlace()
        {
            var camera = Create();

            // The documented example: (60, 50) lies a quarter of the height to the right of the middle.
            var pointer = new Vector2(150, 100);
            AssertPoint(PointAt(camera, pointer), new Vector2(60, 50));
            camera.Zoom(2, pointer);
            AssertView(camera, new Vector2(55, 50), 20);
            AssertPoint(PointAt(camera, pointer), new Vector2(60, 50));
            camera.Zoom(0.5f, pointer);
            AssertView(camera, new Vector2(50, 50), 40);
        }

        [Test]
        public void ZoomWithoutAnAnchorKeepsTheCenter()
        {
            var camera = Create();
            camera.Zoom(2);
            AssertView(camera, new Vector2(50, 50), 20);
            camera.Zoom(2, new Vector2(500, 100));
            AssertView(camera, new Vector2(50, 50), 10);
            camera.Zoom(1, new Vector2(10, 10));
            AssertView(camera, new Vector2(50, 50), 10);
        }

        [Test]
        public void ZoomStopsAtTheLimitsWithoutDrifting()
        {
            var camera = Create();
            var pointer = new Vector2(150, 100);
            camera.SetVisibleHeightLimits(10, 80);
            camera.Zoom(100, pointer);
            AssertView(camera, new Vector2(57.5f, 50), 10);
            AssertPoint(PointAt(camera, pointer), new Vector2(60, 50));
            var limited = camera.View;
            for (int i = 0; i < 100; i++) camera.Zoom(2, pointer);
            Assert.That(camera.View, Is.EqualTo(limited));

            camera.Zoom(0.001f, pointer);
            AssertView(camera, new Vector2(40, 50), 80);
            limited = camera.View;
            for (int i = 0; i < 100; i++) camera.Zoom(0.5f, pointer);
            Assert.That(camera.View, Is.EqualTo(limited));
        }

        // Limits --------------------
        // Control limits
        [Test]
        public void ChangedLimitsApplyAtOnceAroundTheCenter()
        {
            var camera = Create();
            camera.SetVisibleHeightLimits(5, 30);
            AssertView(camera, new Vector2(50, 50), 30);
            camera.SetVisibleHeightLimits(60, 60);
            AssertView(camera, new Vector2(50, 50), 60);
            camera.SetView(new CameraView2D(new Vector2(1, 2), 500, _square));
            AssertView(camera, new Vector2(1, 2), 60);
        }

        [Test]
        public void InvalidLimitsKeepThePreviousOnes()
        {
            var camera = Create();
            camera.SetVisibleHeightLimits(10, 80);
            Assert.Throws<ArgumentException>(() => camera.SetVisibleHeightLimits(20, 19));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.SetVisibleHeightLimits(0, 19));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.SetVisibleHeightLimits(1, float.PositiveInfinity));
            Assert.That((camera.MinVisibleHeight, camera.MaxVisibleHeight), Is.EqualTo((10f, 80f)));
            AssertView(camera, new Vector2(50, 50), 40);
        }

        // World bounds
        [TestCase(SpatialBoundsMode.Logical), TestCase(SpatialBoundsMode.Physical)]
        public void TheWholeScreenStaysInsideTheBounds(SpatialBoundsMode mode)
        {
            using var space = CreateSpace(new Vector2(100, 1000), mode);
            var camera = Create(space);

            // The documented example: 40 units wide inside 0 to 100 leaves 20 to 80 for the center.
            camera.Move(new Vector2(45, 0));
            AssertView(camera, new Vector2(80, 50), 40);
            camera.Move(new Vector2(-500, -500));
            AssertView(camera, new Vector2(20, 20), 40);

            // 120 units do not fit into the width, but still do into the height.
            camera.SetView(new CameraView2D(new Vector2(95, 400), 120, _square));
            AssertView(camera, new Vector2(50, 400), 120);
            camera.Move(new Vector2(10, 0));
            AssertView(camera, new Vector2(50, 400), 120);
        }

        [Test]
        public void BoundsComeAfterTheAnchorAndTheLimits()
        {
            using var space = CreateSpace(new Vector2(100, 100));
            var camera = Create(space);
            camera.SetVisibleHeightLimits(10, 80);
            camera.SetView(new CameraView2D(new Vector2(20, 50), 40, _square));
            camera.Zoom(0.25f, new Vector2(0, 100));

            // The anchor asks for a center of (40, 50), which the bounds already allow at this height.
            AssertView(camera, new Vector2(40, 50), 80);
            camera.SetView(new CameraView2D(new Vector2(80, 50), 40, _square));
            camera.Zoom(0.5f, new Vector2(0, 100));
            AssertView(camera, new Vector2(60, 50), 80);
        }

        [Test]
        public void ADragResumesWhenThePointerReturnsFromTheBounds()
        {
            using var space = CreateSpace(new Vector2(100, 100));
            var camera = Create(space);
            var held = PointAt(camera, _middle);
            camera.BeginDrag(_middle);
            camera.Drag(new Vector2(900, 100));
            AssertView(camera, new Vector2(20, 50), 40);
            camera.Drag(new Vector2(150, 100));
            AssertView(camera, new Vector2(40, 50), 40);
            AssertPoint(PointAt(camera, new Vector2(150, 100)), held);
        }

        [Test]
        public void UpdateFollowsBoundsThatChangedWithoutAControl()
        {
            using var space = new CollisionSpace2D();
            var camera = Create(space);
            camera.SetView(new CameraView2D(new Vector2(500, 50), 40, _square));
            space.SetBounds(new SpatialBounds<Vector2>(Vector2.Zero, new Vector2(100, 100)));
            AssertView(camera, new Vector2(500, 50), 40);
            camera.Update();
            AssertView(camera, new Vector2(80, 50), 40);
            space.ClearBounds();
            camera.Move(new Vector2(100, 0));
            AssertView(camera, new Vector2(180, 50), 40);
        }

        [Test]
        public void TheFirstViewIsAlreadyInsideTheBounds()
        {
            using var space = CreateSpace(new Vector2(100, 100));
            var camera = new MapCameraSystem(new CameraView2D(new Vector2(-50, 500), 40, _square), space);
            AssertView(camera, new Vector2(20, 80), 40);
        }

        // View --------------------
        // Viewport and projection
        [Test]
        public void ANewViewportKeepsTheHeightAndReappliesTheBounds()
        {
            using var space = CreateSpace(new Vector2(100, 100));
            var camera = Create(space);
            camera.Move(new Vector2(30, 0));
            AssertView(camera, new Vector2(80, 50), 40);
            camera.SetViewport(new Viewport(new Vector2(200, 0), new Vector2(400, 200)));
            AssertView(camera, new Vector2(60, 50), 40);
            Assert.That(camera.VisibleSize, Is.EqualTo(new Vector2(80, 40)));

            // Screen positions are measured on the whole screen, not inside the viewport.
            AssertPoint(PointAt(camera, new Vector2(400, 100)), new Vector2(60, 50));
            Assert.That(camera.Project(_middle), Is.Null);
        }

        [Test]
        public void OnlyTheLowerEdgesBelongToTheViewport()
        {
            var viewport = new Viewport(new Vector2(10, 20), new Vector2(30, 40));
            Assert.That(viewport.Contains(new Vector2(10, 20)), Is.True);
            Assert.That(viewport.Contains(new Vector2(39.5f, 59.5f)), Is.True);
            Assert.That(viewport.Contains(new Vector2(40, 30)), Is.False);
            Assert.That(viewport.Contains(new Vector2(20, 60)), Is.False);
            Assert.That(viewport.Contains(new Vector2(9.5f, 30)), Is.False);
            Assert.That(viewport.Center, Is.EqualTo(new Vector2(25, 40)));
        }

        [Test]
        public void APointerFollowsTheControlledView()
        {
            using var world = new SpatialFixture2D();
            world.Overlaps.AddRange(new[] { world.First, world.Second });
            var camera = Create(world.Space);
            var manager = world.Space.QueryManager;
            var pointer = new Pointer<Vector2>(manager, "mouse");
            var click = new SharedRaySelector<Vector2>(pointer);
            Point();
            AssertPoint(world.LastPoint, new Vector2(50, 50));
            Assert.That(click.Select()[0], Is.SameAs(world.First));

            // The same view keeps the cycling order, even when it was made again.
            var view = camera.View;
            camera.SetView(new CameraView2D(view.Center, view.Height, view.Viewport));
            Assert.That(camera.View, Is.Not.SameAs(view));
            Point();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            camera.Move(new Vector2(5, 0));
            Point();
            AssertPoint(world.LastPoint, new Vector2(55, 50));
            Assert.That(click.SelectNext()[0], Is.SameAs(world.First));

            var queries = world.QueryCount;
            camera.BeginDrag(_middle);
            camera.Drag(Vector2.Zero);
            camera.Zoom(2, _middle);
            Assert.That(world.QueryCount, Is.EqualTo(queries), "2D anchors do not query the space.");
            Assert.That(camera.Project(new Vector2(-1, 0)), Is.Null);

            void Point()
            {
                pointer.Position = camera.Project(_middle).Value;
                manager.Update();
            }
        }

        // Failures --------------------
        // Values
        [Test]
        public void InvalidValuesKeepTheView()
        {
            var camera = Create();
            var view = camera.View;
            var invalid = new Vector2(float.NaN, 0);
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Move(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.BeginDrag(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Drag(invalid));
            foreach (var factor in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => camera.Zoom(factor));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Zoom(2, invalid));
            Assert.Throws<ArgumentNullException>(() => camera.SetView(null));
            Assert.Throws<ArgumentException>(() => camera.SetViewport(default));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Move(new Vector2(float.MaxValue, 0) * 2));
            Assert.That(camera.View, Is.SameAs(view));
        }

        [Test]
        public void InvalidViewsCannotBeMade()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Viewport(Vector2.Zero, new Vector2(0, 100)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Viewport(Vector2.Zero, new Vector2(100, 0)));
            Assert.Throws<ArgumentException>(() => new CameraView2D(Vector2.Zero, 1, default));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CameraView2D(Vector2.Zero, 0, _square));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new CameraView2D(new Vector2(0, float.NaN), 1, _square));
            Assert.Throws<ArgumentNullException>(() => new MapCameraSystem(null));
        }

        // Space lifetime
        [Test]
        public void ADisposedSpaceStopsTheControlsButKeepsTheView()
        {
            var space = CreateSpace(new Vector2(100, 100));
            var camera = Create(space);
            camera.BeginDrag(_middle);
            var view = camera.View;
            space.Dispose();
            foreach (var control in new Action[]
            {
                camera.Update,
                () => camera.Move(Vector2.One),
                () => camera.BeginDrag(_middle),
                () => camera.Drag(Vector2.Zero),
                () => camera.Zoom(2),
                () => camera.SetView(view),
                () => camera.SetViewport(_square),
                () => camera.SetVisibleHeightLimits(1, 2),
            })
            {
                Assert.Throws<ObjectDisposedException>(() => control());
            }

            Assert.DoesNotThrow(camera.EndDrag);
            Assert.That(camera.View, Is.SameAs(view));
            Assert.That(camera.MaxVisibleHeight, Is.EqualTo(float.MaxValue));
            Assert.Throws<ObjectDisposedException>(() => Create(space));
        }

        private static MapCameraSystem Create(CollisionSpace<Vector2> space = null) =>
            new(new CameraView2D(new Vector2(50, 50), 40, _square), space);

        private static CollisionSpace2D CreateSpace(Vector2 max, SpatialBoundsMode mode = SpatialBoundsMode.Logical)
        {
            var space = new CollisionSpace2D();
            space.SetBounds(new SpatialBounds<Vector2>(Vector2.Zero, max), mode);
            return space;
        }

        private static Vector2 PointAt(MapCameraSystem camera, Vector2 screenPosition) =>
            camera.Project(screenPosition).Value;

        private static void AssertPoint(Vector2 actual, Vector2 expected) =>
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(1e-4f), $"{actual} instead of {expected}");

        private static void AssertView(MapCameraSystem camera, Vector2 center, float height)
        {
            AssertPoint(camera.View.Center, center);
            Assert.That(camera.View.Height, Is.EqualTo(height).Within(1e-4f));
        }
    }
}
