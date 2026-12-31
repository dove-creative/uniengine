using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystemRapier")]
    public class SpatialMove2DTests
    {
        private const float Margin = 0.0075f;
        private CollisionAgency2DRapier _agency;
        private CollisionSpace2D _space;
        private readonly List<string> _log = new();


        [SetUp]
        public void SetUp()
        {
            _agency = new CollisionAgency2DRapier();
            _space = new CollisionSpace2D { ContactMargin = Margin };
            _space.Connect(_agency);
        }

        [TearDown]
        public void TearDown()
        {
            _space.Dispose();
            _agency.Dispose();
            _log.Clear();
        }

        private static Transform2D Pose(float x, float y = 0f, float degrees = 0f) => new(new Vector2(x, y), degrees);

        private BoxCollider2D Box(float x, float y, float width = 1f, float height = 1f, float degrees = 0f,
            uint layers = 1U, uint masks = uint.MaxValue) =>
            _space.CreateBoxCollider(new object(), new Vector2(width, height), Pose(x, y, degrees), null,
                layers, masks);

        private ColliderCallbacks<Vector2> Log(string name) => new(
            _ => _log.Add(name + ".CollisionEnter"), _ => _log.Add(name + ".CollisionStay"),
            _ => _log.Add(name + ".CollisionExit"), _ => _log.Add(name + ".TriggerEnter"),
            _ => _log.Add(name + ".TriggerStay"), _ => _log.Add(name + ".TriggerExit"));

        private ColliderHandle2D Mover(string shape, float x, float y) => shape switch
        {
            "box" => _space.CreateBoxCollider(new object(), Vector2.One, Pose(x, y)),
            "circle" => _space.CreateCircleCollider(new object(), 0.5f, Pose(x, y)),
            _ => _space.CreateCapsuleCollider(new object(), new Vector2(1f, 2f), pose: Pose(x, y)),
        };

        private string[] Drain()
        {
            var names = _log.ToArray();
            _log.Clear();
            return names;
        }

        private static void Move(ColliderHandle2D collider, Vector2 translation)
        {
            var pose = collider.Pose;
            pose = new Transform2D(pose.Position + translation * collider.CastMove(translation).Fraction,
                pose.Rotation);
            collider.Pose = pose;
        }

        [TestCase("box"), TestCase("circle"), TestCase("capsule")]
        public void MoveStopsAtTheRealSurfaceAndMovesNothing(string shape)
        {
            var wall = Box(5f, 0f, 1f, 10f);
            var mover = Mover(shape, 0f, 0f);

            var result = mover.CastMove(new Vector2(10f, 0f));
            Assert.That(result.IsBlocked, Is.True);
            Assert.That(result.Fraction * 10f, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(result.Collider, Is.SameAs(wall));
            Assert.That(result.Point.X, Is.EqualTo(4.5f).Within(1e-3f));
            Assert.That(Vector2.Distance(result.Normal, -Vector2.UnitX), Is.LessThan(1e-3f));
            Assert.That(mover.Pose.Position, Is.EqualTo(Vector2.Zero));

            var free = mover.CastMove(new Vector2(3.9f, 0f));
            Assert.That((free.Fraction, free.IsBlocked, free.Collider), Is.EqualTo((1f, false, (object)null)));
            Assert.That(mover.CastMove(Vector2.Zero).Fraction, Is.EqualTo(1f));
        }

        // Every length here ends inside the margin, where only the shrunk shape would still be free.
        [TestCase(0.001f), TestCase(0.004f), TestCase(0.0074f), TestCase(0.02f)]
        public void ShortMovesDoNotEnterTheMargin(float step)
        {
            Box(5f, 0f, 1f, 10f);
            var mover = Box(3.99f, 0f);
            for (var index = 0; index < 30; index++) Move(mover, new Vector2(step, 0f));
            Assert.That(mover.Pose.Position.X, Is.EqualTo(4f).Within(1e-4f));
        }

        // A speed that fades by a constant ratio every frame passes through all of these.
        [TestCase(1e-6f), TestCase(1e-25f), TestCase(1e-40f), TestCase(float.Epsilon)]
        public void FadingMovesAndTurnsAreChecked(float amount)
        {
            Box(5f, 0f, 1f, 10f);
            var mover = Box(0f, 0f);
            foreach (var x in new[] { 0f, 4f })
            {
                mover.Pose = Pose(x);
                Assert.That(mover.CastMove(new Vector2(amount, 0f)).Fraction, Is.EqualTo(x == 0f ? 1f : 0f));
                Assert.That(mover.CastMove(new Vector2(-amount, amount)).IsBlocked, Is.False);
                Assert.DoesNotThrow(() => mover.CastRotate(amount));
                Assert.DoesNotThrow(() => mover.CastRotate(-amount));
            }
        }

        [Test]
        public void MovesIntoATurnedSurfaceStopWithinTheMargin()
        {
            var wall = Box(5f, 0f, 1f, 20f, 30f);
            var mover = _space.CreateCircleCollider(new object(), 0.5f, Pose(0f));
            var result = mover.CastMove(new Vector2(10f, 0f));
            Assert.That(result.Collider, Is.SameAs(wall));
            // The surface is 0.5 from the center of the wall and the direction meets it at 30 degrees.
            Assert.That(result.Fraction * 10f, Is.EqualTo(5f - 1f / MathF.Cos(MathF.PI / 6f)).Within(1e-3f));

            var box = Box(0f, 0f, layers: 1U);
            mover.Dispose();
            var expected = 5f - (0.5f + 0.5f * (MathF.Cos(MathF.PI / 6f) + 0.5f)) / MathF.Cos(MathF.PI / 6f);
            Assert.That(box.CastMove(new Vector2(10f, 0f)).Fraction * 10f, Is.EqualTo(expected).Within(Margin));
        }

        [TestCase("box"), TestCase("circle"), TestCase("capsule")]
        public void WalkingOverTilesNeverCatchesTheSeams(string shape)
        {
            for (var index = -2; index < 14; index++) Box(index * 0.5f, -0.25f, 0.5f, 0.5f);
            Box(6.75f, 1f, 0.5f, 2f);
            var height = shape == "capsule" ? 1f : 0.5f;
            var mover = Mover(shape, 0f, height);
            for (var index = 1; index <= 100; index++)
            {
                Move(mover, new Vector2(0f, -0.05f));
                Move(mover, new Vector2(0.05f, 0f));
                Assert.That(mover.Pose.Position.X, Is.EqualTo(index * 0.05f).Within(1e-3f));
                Assert.That(mover.Pose.Position.Y, Is.EqualTo(height).Within(1e-3f));
            }
            for (var index = 0; index < 40; index++) Move(mover, new Vector2(0.05f, 0f));
            Assert.That(mover.Pose.Position.X, Is.EqualTo(6f).Within(1e-3f));
        }

        [Test]
        public void TouchedAndOverlappedCollidersBlockOnlyMovesIntoThem()
        {
            Box(0f, -1f, 20f, 1f, 0f);
            var mover = Box(0f, 0f);
            foreach (var depth in new[] { 0f, 0.003f, 0.1f })
            {
                mover.Pose = Pose(0f, -depth);
                Assert.That(mover.CastMove(new Vector2(0f, -1f)).Fraction, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(mover.CastMove(new Vector2(0f, 1f)).IsBlocked, Is.False);
                Assert.That(mover.CastMove(new Vector2(3f, 0f)).IsBlocked, Is.False);
            }
        }

        [Test]
        public void MovesUseFiltersOfBothSidesAndIgnoreTriggersAndTheColliderItself()
        {
            var mover = Box(0f, 0f, layers: 1U, masks: 2U | 4U);
            Box(2f, 0f, layers: 8U);
            Box(3f, 0f, layers: 2U, masks: 4U);
            var trigger = Box(4f, 0f, layers: 2U);
            var wall = Box(6f, 0f, layers: 4U);
            trigger.IsTrigger = true;

            // Colliders keep the filters they were created with even before the first update.
            Assert.That(mover.CastMove(new Vector2(20f, 0f)).Collider, Is.SameAs(trigger));
            _space.Refresh();
            var result = mover.CastMove(new Vector2(20f, 0f));
            Assert.That(result.Collider, Is.SameAs(wall));
            Assert.That(result.Fraction * 20f, Is.EqualTo(5f).Within(1e-3f));

            // Later changes wait for the next update or refresh.
            wall.Layers = 8U;
            Assert.That(mover.CastMove(new Vector2(20f, 0f)).Collider, Is.SameAs(wall));
            _space.Refresh();
            Assert.That(mover.CastMove(new Vector2(20f, 0f)).IsBlocked, Is.False);
            wall.Layers = 4U;
            _space.Refresh();
            wall.Enabled = false;
            _space.Refresh();
            Assert.That(mover.CastMove(new Vector2(20f, 0f)).IsBlocked, Is.False);
        }

        [Test]
        public void PhysicalBoundsBlockMovesAndTurns()
        {
            _space.SetBounds(new SpatialBounds<Vector2>(new Vector2(-5f), new Vector2(5f)), SpatialBoundsMode.Physical);
            var mover = Box(0f, 0f, layers: 8U, masks: 16U);
            var result = mover.CastMove(new Vector2(0f, 10f));
            Assert.That(result.Fraction * 10f, Is.EqualTo(4.5f).Within(1e-4f));
            Assert.That(result.Collider.Subject, Is.SameAs(_space));
            mover.Pose = Pose(4.5f, 0f);
            Assert.That(mover.CastRotate(30f).Collider.Subject, Is.SameAs(_space));
            Assert.That(_space.OverlapCollider(mover, 1f), Is.Empty);
        }

        [Test]
        public void ChecksSeePosesChangedSinceTheLastUpdate()
        {
            var first = Box(0f, 0f);
            var second = Box(3f, 0f);
            _space.Update(0.02f);
            second.Pose = Pose(10f);
            Assert.That(first.CastMove(new Vector2(5f, 0f)).IsBlocked, Is.False);
            Assert.That(_space.OverlapCollider(first, 2.5f), Is.Empty);
            second.Pose = Pose(2f);
            Assert.That(first.CastMove(new Vector2(5f, 0f)).Fraction, Is.EqualTo(0.2f).Within(1e-4f));
            Assert.That(_space.OverlapCollider(first, 1.01f), Is.EqualTo(new[] { second }));
            second.Dispose();
            Assert.That(first.CastMove(new Vector2(5f, 0f)).IsBlocked, Is.False);
        }

        [Test]
        public void ContactsFoundByChecksAreReportedByTheNextUpdateOrRefresh()
        {
            var first = _space.CreateBoxCollider("A", Vector2.One, Pose(0f), Log("A"));
            var second = _space.CreateBoxCollider("B", Vector2.One, Pose(5f), Log("B"));
            _space.Update(0.02f);

            second.Pose = Pose(0.8f);
            first.CastMove(Vector2.UnitX);
            Assert.That(Drain(), Is.Empty);
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionEnter", "B.CollisionEnter" }));
            Assert.That(first.Collisions.Single().ContactPoints, Is.Not.Empty);
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionStay", "B.CollisionStay" }));

            second.Pose = Pose(5f);
            first.CastRotate(10f);
            Assert.That(Drain(), Is.Empty);
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionExit", "B.CollisionExit" }));

            // A contact that came and went between two updates is reported whole.
            second.Pose = Pose(0.8f);
            first.CastMove(Vector2.UnitX);
            second.Pose = Pose(5f);
            first.CastMove(Vector2.UnitX);
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[]
            {
                "A.CollisionEnter", "B.CollisionEnter", "A.CollisionExit", "B.CollisionExit",
            }));
            Assert.That(first.Collisions, Is.Empty);
        }

        [Test]
        public void ChecksInsideCallbacksWorkButRefreshDoesNot()
        {
            var fraction = 0f;
            Exception nested = null;
            BoxCollider2D mover = null;
            Box(3f, 0f);
            mover = _space.CreateBoxCollider(new object(), Vector2.One, Pose(0f), new ColliderCallbacks<Vector2>(
                triggerEnter: _ =>
                {
                    fraction = mover.CastMove(new Vector2(4f, 0f)).Fraction;
                    nested = Assert.Catch(() => _space.Refresh());
                }));
            Box(0f, 0.5f).IsTrigger = true;
            _space.Refresh();
            Assert.That(fraction, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(nested, Is.TypeOf<InvalidOperationException>());
        }

        [TestCase("box"), TestCase("circle"), TestCase("capsule")]
        public void OverlapColliderMeasuresFromTheSurface(string shape)
        {
            var mover = Mover(shape, 0f, 0f);
            var near = Box(1.007f, 0f);
            var far = Box(-1.008f, 0f);
            near.IsTrigger = true;
            _space.Refresh();
            Assert.That(_space.OverlapCollider(mover, Margin), Is.EqualTo(new[] { near }));
            Assert.That(_space.OverlapCollider(mover), Is.Empty);
            Assert.That(_space.OverlapCollider(mover, 0.01f), Is.EquivalentTo(new[] { near, far }));
            Assert.That(_space.OverlapCollider(mover, 0.01f, new SpatialQueryFilter(uint.MaxValue, false)),
                Is.EqualTo(new[] { far }));
            Assert.That(_space.OverlapCollider(mover, 0.01f, new SpatialQueryFilter(2U)), Is.Empty);
        }

        [Test]
        public void OverlapColliderRoundsTheCornersOfABox()
        {
            var mover = Box(0f, 0f);
            var corner = _space.CreateCircleCollider(new object(), 0.1f, Pose(1f, 1f));
            var distance = MathF.Sqrt(0.5f) - 0.1f;
            Assert.That(_space.OverlapCollider(mover, distance - 1e-3f), Is.Empty);
            Assert.That(_space.OverlapCollider(mover, distance + 1e-3f), Is.EqualTo(new[] { corner }));
        }

        // A corner of the unit box above a floor reaches it when half the diagonal times sin(45 + angle) is the height.
        [TestCase(0.51f), TestCase(0.55f), TestCase(0.6f), TestCase(0.65f), TestCase(0.69f)]
        public void TurnStopsWhereTheRealCornerTouches(float height)
        {
            var floor = Box(0f, -0.5f, 20f, 1f);
            var mover = Box(0f, height);
            var expected = MathF.Asin(height / MathF.Sqrt(0.5f)) * 180f / MathF.PI - 45f;
            foreach (var degrees in new[] { 45f, -45f, 90f, 720f })
            {
                var result = mover.CastRotate(degrees);
                Assert.That(result.Collider, Is.SameAs(floor), $"{degrees}");
                Assert.That(result.Fraction * MathF.Abs(degrees), Is.EqualTo(expected).Within(0.05f), $"{degrees}");
                Assert.That(result.Normal.Y, Is.EqualTo(1f).Within(1e-3f));
            }
            Assert.That(mover.CastRotate(expected - 0.1f).IsBlocked, Is.False);
            Assert.That(mover.Pose.Rotation, Is.EqualTo(0f));
        }

        [Test]
        public void ACornerThatPassesWithinTheMarginDoesNotBlockTheTurn()
        {
            // The corner would enter the floor by 0.0071, which the shrunk shape does not reach.
            Box(0f, -0.5f, 20f, 1f);
            Assert.That(Box(0f, 0.7f).CastRotate(90f).IsBlocked, Is.False);
        }

        [TestCase(0), TestCase(1), TestCase(2)]
        public void LongTurnsFindThinColliders(int seed)
        {
            var random = new Random(seed);
            var bar = Box(0f, 0f, 2f, 0.2f);
            bar.Offset = Vector2.UnitX;
            for (var index = 0; index < 100; index++)
            {
                var angle = 20f + (float)random.NextDouble() * 320f;
                var radius = 0.5f + (float)random.NextDouble() * 1.4f;
                var radians = angle * MathF.PI / 180f;
                using var post = _space.CreateCircleCollider(new object(), 0.01f,
                    Pose(MathF.Cos(radians) * radius, MathF.Sin(radians) * radius));
                var gap = MathF.Asin(0.11f / radius) * 180f / MathF.PI;
                var left = bar.CastRotate(360f);
                var right = bar.CastRotate(-360f);
                Assert.That(left.Fraction * 360f, Is.EqualTo(angle - gap).Within(0.05f), $"{angle} {radius}");
                Assert.That(right.Fraction * 360f, Is.EqualTo(360f - angle - gap).Within(0.05f), $"{angle} {radius}");
            }
        }

        [TestCase(0.5f), TestCase(0.503f)]
        public void SmallTurnsDoNotEnterTheMargin(float height)
        {
            Box(0f, -0.5f, 20f, 1f);
            var mover = Box(0f, height);
            for (var index = 0; index < 40; index++)
            {
                var angle = mover.Pose.Rotation + 0.1f * mover.CastRotate(0.1f).Fraction;
                mover.Pose = Pose(0f, height, angle);
            }
            var expected = MathF.Asin(height / MathF.Sqrt(0.5f)) * 180f / MathF.PI - 45f;
            Assert.That(mover.Pose.Rotation, Is.EqualTo(expected).Within(0.02f));
        }

        [Test]
        public void TurnGoesAroundThePoseAndLeavesTouchedSurfaces()
        {
            // The bar reaches from the pose to the right, so it turns like the hand of a clock.
            var bar = Box(0f, 0f, 2f, 0.2f);
            bar.Offset = Vector2.UnitX;
            var above = Box(0f, 1.5f, 0.2f, 1f);
            var result = bar.CastRotate(180f);
            Assert.That(result.Collider, Is.SameAs(above));
            Assert.That(result.Fraction * 180f, Is.InRange(75f, 90f));
            Assert.That(bar.CastRotate(-180f).Collider, Is.Null);

            // Turning away from a surface the bar rests on is free, and turning into it is not.
            Box(1f, -0.6f, 4f, 1f);
            Assert.That(bar.CastRotate(45f).IsBlocked, Is.False);
            Assert.That(bar.CastRotate(-45f).Fraction, Is.EqualTo(0f).Within(1e-3f));
            var circle = _space.CreateCircleCollider(new object(), 0.5f, Pose(20f));
            Assert.That(circle.CastRotate(400f).IsBlocked, Is.False);
        }

        [Test]
        public void UnconnectedAndInvalidUsesFollowTheQueryRules()
        {
            using var other = new CollisionSpace2D();
            var reserved = other.CreateBoxCollider(new object(), Vector2.One);
            Assert.That(reserved.CastMove(Vector2.UnitX).IsBlocked, Is.False);
            Assert.That(other.OverlapCollider(reserved, 1f), Is.Empty);
            Assert.DoesNotThrow(() => other.Refresh());

            var mover = Box(0f, 0f);
            Assert.Throws<ArgumentException>(() => _space.OverlapCollider(reserved, 1f));
            Assert.Throws<ArgumentNullException>(() => _space.OverlapCollider(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => _space.OverlapCollider(mover, -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => _space.ContactMargin = -1f);
            Assert.Throws<ArgumentOutOfRangeException>(() => mover.CastMove(new Vector2(float.NaN, 0f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => mover.CastRotate(float.PositiveInfinity));
            mover.Dispose();
            Assert.Throws<ObjectDisposedException>(() => mover.CastMove(Vector2.UnitX));
            Assert.Throws<ObjectDisposedException>(() => _space.OverlapCollider(mover));
        }

        [Test]
        public void AShapeThinnerThanTheMarginIsStillChecked()
        {
            Box(5f, 0f, 1f, 10f);
            var mover = Box(0f, 0f, 0.01f, 0.01f);
            Assert.That(mover.CastMove(new Vector2(10f, 0f)).Fraction * 10f, Is.EqualTo(4.495f).Within(1e-3f));
        }
    }

    [TestFixture, Category("SpatialSystem")]
    public class SpatialMoveSupport2DTests
    {
        [Test]
        public void EnginesWithoutMoveChecksRefuseThem()
        {
            using var fixture = new SpatialFixture2D();
            Assert.Throws<NotSupportedException>(() => fixture.First.CastMove(Vector2.UnitX));
            Assert.Throws<NotSupportedException>(() => fixture.First.CastRotate(10f));
            Assert.Throws<NotSupportedException>(() => fixture.Space.OverlapCollider(fixture.First, 1f));
            Assert.Throws<NotSupportedException>(() => fixture.Space.Refresh());
            fixture.Space.Update(0.02f);
            Assert.That(fixture.UpdateCount, Is.EqualTo(1));
        }
    }
}
