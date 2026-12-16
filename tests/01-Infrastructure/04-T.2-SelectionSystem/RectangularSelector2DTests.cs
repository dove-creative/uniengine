using System;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SelectionSystem")]
    public class RectangularSelector2DTests
    {
        private CollisionAgency2DRapier _agency;
        private CollisionSpace2D _space;
        private RectangularSelector2D _rectangle;


        [SetUp]
        public void SetUp()
        {
            _agency = new CollisionAgency2DRapier();
            _space = new CollisionSpace2D();
            _space.Connect(_agency);
            _rectangle = new RectangularSelector2D(_space);
        }

        [TearDown]
        public void TearDown()
        {
            _space.Dispose();
            _agency.Dispose();
        }

        private BoxCollider2D Box(float x, float y = 0f, float degrees = 0f, uint layers = 1U,
            uint masks = uint.MaxValue) =>
            _space.CreateBoxCollider(new object(), Vector2.One * 2f,
                new Transform2D(new Vector2(x, y), degrees), layers: layers, masks: masks);

        private void Set(float startX, float startY, float endX, float endY)
        {
            _rectangle.Start = new Vector2(startX, startY);
            _rectangle.End = new Vector2(endX, endY);
        }

        [Test]
        public void EveryShapeTheRectangleTouchesIsFoundFromAnyCorner()
        {
            var first = Box(0f);
            var overlapping = Box(0.5f);
            var partial = Box(5f);
            Box(8f);
            Box(2f, 5f);
            _space.Update(0.02f);
            var expected = new ColliderHandle[] { first, overlapping, partial };

            // The right edge reaches only a thin strip of the third box, whose center lies outside.
            foreach (var (left, right) in new[] { (-2f, 4.2f), (4.2f, -2f) })
                foreach (var (bottom, top) in new[] { (-1f, 1f), (1f, -1f) })
                {
                    Set(left, bottom, right, top);
                    Assert.That(_rectangle.Select(), Is.EquivalentTo(expected));
                }

            Set(2f, -1f, 3.8f, 1f);
            Assert.That(_rectangle.Select(), Is.Empty);
        }

        [Test]
        public void TheShapeCountsInsteadOfItsBounds()
        {
            var turned = Box(0f, degrees: 45f);
            _space.Update(0.02f);

            // The corner of the bounds is empty because the turned box is a diamond.
            Set(1.1f, 1.1f, 1.3f, 1.3f);
            Assert.That(_rectangle.Select(), Is.Empty);
            Set(0.5f, 0.5f, 1.3f, 1.3f);
            Assert.That(_rectangle.Select(), Is.EqualTo(new[] { turned }));
        }

        [Test]
        public void ARectangleWithoutAnAreaFindsWhatItTouches()
        {
            var first = Box(0f);
            var second = Box(5f);
            _space.Update(0.02f);

            Set(-2f, 0f, 6f, 0f);
            Assert.That(_rectangle.Select(), Is.EquivalentTo(new[] { first, second }));
            Set(5f, -3f, 5f, 3f);
            Assert.That(_rectangle.Select(), Is.EqualTo(new[] { second }));
            Set(0f, 0f, 0f, 0f);
            Assert.That(_rectangle.Select(), Is.EqualTo(new[] { first }));
            Set(2.5f, 0f, 2.5f, 0f);
            Assert.That(_rectangle.Select(), Is.Empty);
        }

        [Test]
        public void FiltersDisabledTargetsAndPhysicalWallsAreRespected()
        {
            _space.SetBounds(new SpatialBounds<Vector2>(new(-10f), new(10f)), SpatialBoundsMode.Physical);
            var unit = Box(0f, layers: 1U << 1);
            var structure = Box(3f, layers: 1U << 2);
            var closed = Box(-3f, masks: 0U);
            _space.Update(0.02f);
            Set(-20f, -20f, 20f, 20f);
            Assert.That(_rectangle.Select(), Is.EquivalentTo(new[] { unit, structure }));
            _rectangle.Masks = 1U << 2;
            Assert.That(_rectangle.Select(), Is.EqualTo(new[] { structure }));
            _rectangle.Masks = uint.MaxValue;
            closed.Masks = 1U << 5;
            _space.Update(0.02f);
            _rectangle.Layers = 1U << 5;
            Assert.That(_rectangle.Select(), Is.EquivalentTo(new[] { unit, structure, closed }));
            unit.Enabled = false;
            _space.Update(0.02f);
            Assert.That(_rectangle.Select(), Is.EquivalentTo(new[] { structure, closed }));
        }

        [Test]
        public void TheSpaceAndTheCornersAreValidated()
        {
            Assert.Throws<ArgumentNullException>(() => new RectangularSelector2D(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => _rectangle.Start = new Vector2(float.NaN, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => _rectangle.End = new Vector2(0f, float.PositiveInfinity));
            using var waiting = new CollisionSpace2D();
            Assert.That(new RectangularSelector2D(waiting).Select(), Is.Empty);
            _space.Dispose();
            Assert.Throws<ObjectDisposedException>(() => _rectangle.Select());
        }
    }
}
