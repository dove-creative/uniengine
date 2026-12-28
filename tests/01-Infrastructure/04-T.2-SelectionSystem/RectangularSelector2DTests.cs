using System;
using System.Linq;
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
        public void ATurnedRectangleKeepsItsCorners()
        {
            // Along the diagonal lies one side of the rectangle, or the way between two of its corners.
            var onWay = Box(5f, 5f);
            var beside = Box(9f, 1f);
            _space.Update(0.02f);
            Set(0f, 0f, 10f, 10f);
            Assert.That(_rectangle.Corners, Is.EqualTo(new Vector2[] { new(0f, 0f), new(10f, 0f), new(10f, 10f),
                new(0f, 10f) }));
            Assert.That(_rectangle.Select(), Is.EquivalentTo(new[] { onWay, beside }));

            _rectangle.Rotation = 45f;
            Assert.That(_rectangle.Select(), Is.EqualTo(new[] { onWay }));
            Assert.That((_rectangle.Start, _rectangle.End), Is.EqualTo((Vector2.Zero, new Vector2(10f, 10f))));

            // Half a turn is the same rectangle, and at a right angle the sides only change their names.
            foreach (var (rotation, second) in new[]
            {
                (0f, new Vector2(10f, 0f)), (90f, new Vector2(0f, 10f)), (-180f, new Vector2(10f, 0f)),
                (30f, new Vector2(11.830f, 6.830f)), (-30f, new Vector2(3.170f, -1.830f)),
            })
            {
                _rectangle.Rotation = rotation;
                var corners = _rectangle.Corners;
                Assert.That(Vector2.Distance(corners[1], second), Is.LessThan(0.001f), $"{rotation}");
                Assert.That(Vector2.Distance(corners[0] + corners[2], corners[1] + corners[3]), Is.LessThan(0.001f));
            }
        }

        [Test]
        public void OnlyWhatLiesInsideAsAWholeIsFound()
        {
            var inside = Box(0f);
            var cut = Box(5f);
            var circle = _space.CreateCircleCollider(new object(), 1f, new Transform2D(new Vector2(0f, 5f), 0f));
            var around = _space.CreateBoxCollider(new object(), Vector2.One * 30f);
            _space.Update(0.02f);
            _rectangle.IsEnclosing = true;

            // From any corner, as without it.
            foreach (var (left, right) in new[] { (-2f, 5f), (5f, -2f) })
                foreach (var (bottom, top) in new[] { (-2f, 6.1f), (6.1f, -2f) })
                {
                    Set(left, bottom, right, top);
                    Assert.That(_rectangle.Select(), Is.EquivalentTo(new ColliderHandle[] { inside, circle }));
                }

            _rectangle.IsEnclosing = false;
            Assert.That(_rectangle.Select(), Is.EquivalentTo(new ColliderHandle[] { inside, circle, cut, around }));
            // Nothing lies in a line or in a point.
            _rectangle.IsEnclosing = true;
            Set(-2f, 0f, 9f, 0f);
            Assert.That(_rectangle.Select(), Is.Empty);
            Set(0f, 0f, 0f, 0f);
            Assert.That(_rectangle.Select(), Is.Empty);
        }

        // Against the corners of boxes that lie anywhere, seen from the sides of the rectangle and from their own.
        [Test]
        public void EveryRotationFindsWhatLiesThere([Values(0, 1, 2)] int seed)
        {
            var random = new Random(seed);
            var shapes = Enumerable.Range(0, 40).Select(_ =>
            {
                var pose = new Transform2D(Place(20f), Next(-180f, 180f));
                var size = new Vector2(Next(0.5f, 6f), Next(0.5f, 6f));
                return (Handle: _space.CreateBoxCollider(new object(), size, pose), Corners: GetCorners(pose, size));
            }).ToArray();
            _space.Update(0.02f);

            for (int step = 0; step < 100; step++)
            {
                (_rectangle.Start, _rectangle.End, _rectangle.Rotation) = (Place(20f), Place(20f), Next(-360f, 360f));
                var corners = _rectangle.Corners.ToArray();
                foreach (var isEnclosing in new[] { false, true })
                {
                    _rectangle.IsEnclosing = isEnclosing;
                    var found = _rectangle.Select();
                    foreach (var (handle, own) in shapes)
                    {
                        var gap = isEnclosing ? FindGap(corners, own, isInside: true)
                            : MathF.Max(FindGap(corners, own), FindGap(own, corners));
                        // Too near to tell.
                        if (MathF.Abs(gap) > 0.01f) Assert.That(found.Contains(handle), Is.EqualTo(gap < 0f), $"{gap}");
                    }
                }
            }

            float Next(float from, float to) => from + (to - from) * (float)random.NextDouble();
            Vector2 Place(float reach) => new(Next(-reach, reach), Next(-reach, reach));

            static Vector2[] GetCorners(Transform2D pose, Vector2 size)
            {
                var (sin, cos) = MathF.SinCos(pose.Rotation * MathF.PI / 180f);
                var (along, across) = (new Vector2(cos, sin) * size.X / 2f, new Vector2(-sin, cos) * size.Y / 2f);
                return new[]
                {
                    pose.Position - along - across, pose.Position + along - across,
                    pose.Position + along + across, pose.Position - along + across,
                };
            }

            // How far another box lies outside of the sides of a box, or its farthest corner. Negative inside.
            static float FindGap(Vector2[] box, Vector2[] other, bool isInside = false) =>
                new[] { box[1] - box[0], box[3] - box[0] }.Select(Vector2.Normalize).Max(axis =>
                {
                    var (own, others) = (box.Select(place => Vector2.Dot(place, axis)).ToArray(),
                        other.Select(place => Vector2.Dot(place, axis)).ToArray());
                    return isInside ? MathF.Max(own.Min() - others.Min(), others.Max() - own.Max())
                        : MathF.Max(own.Min() - others.Max(), others.Min() - own.Max());
                });
        }

        [Test]
        public void TheSpaceAndTheCornersAreValidated()
        {
            foreach (var wrong in new[] { float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => _rectangle.Rotation = wrong);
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
