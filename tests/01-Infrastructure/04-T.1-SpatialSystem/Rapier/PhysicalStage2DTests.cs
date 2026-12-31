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
    // The situations of a small stage of 8 by 6 meters where characters are moved by commands and by physics.
    // They come from the physics tests of BlackPy, at one meter for every 100 of its units.
    [TestFixture, Category("SpatialSystemRapier")]
    public class PhysicalStage2DTests
    {
        private const float Step = 1f / 120f;
        private const float Touching = 0.0075f;
        private const float Tolerance = 0.008f;
        private PhysicalAgency2DRapier _agency;
        private PhysicalSpace2D _space;


        [SetUp]
        public void SetUp()
        {
            _agency = new PhysicalAgency2DRapier();
            _space = new PhysicalSpace2D { Gravity = new Vector2(0f, -9.8f), ContactMargin = Touching };
            _space.Connect(_agency);
            _space.SetBounds(new SpatialBounds<Vector2>(new Vector2(-4f, -3f), new Vector2(4f, 3f)),
                SpatialBoundsMode.Physical);
        }

        [TearDown]
        public void TearDown()
        {
            _space.Dispose();
            _agency.Dispose();
        }

        private RigidbodyHandle2D Actor(BodyType2D type, float x = 0f, float y = 0f, float width = 0.5f,
            float height = 0.5f, float heading = 0f)
        {
            var body = _space.CreateBody(new object(), type, new Transform2D(new Vector2(x, y), heading));
            body.FreezeRotation = true;
            body.ContinuousDetection = type == BodyType2D.Dynamic;
            body.CreateBoxCollider(new Vector2(width, height)).Friction = 0.6f;
            return body;
        }

        private RigidbodyHandle2D Falling(float x = 0f, float y = 0f) => Actor(BodyType2D.Dynamic, x, y);
        private RigidbodyHandle2D Solid(float x = 0f, float y = 0f) => Actor(BodyType2D.Kinematic, x, y);
        private static BoxCollider2D Box(RigidbodyHandle2D body) => (BoxCollider2D)body.Colliders[0];
        private static void Push(RigidbodyHandle2D body, float x, float y) =>
            body.AddForce(new Vector2(x, y), ForceMode2D.Impulse);

        private void Run(float seconds)
        {
            for (var index = 0; index < MathF.Round(seconds / Step); index++) _space.Update(Step);
        }

        private static void Move(RigidbodyHandle2D body, float x, float y)
        {
            var translation = new Vector2(x, y);
            body.Position += translation * body.CastMove(translation).Fraction;
        }

        private static void Turn(RigidbodyHandle2D body, float degrees) =>
            body.Pose = new Transform2D(body.Position,
                body.Pose.Rotation + degrees * body.CastRotate(degrees).Fraction);

        private object[] Contacts(RigidbodyHandle2D body) =>
            _space.OverlapCollider(body.Colliders[0], Touching).Select(collider => collider.Subject).ToArray();

        [Test]
        public void ABodyFallsAndSettlesOnTheStageFloor()
        {
            var body = Falling();
            Run(0.2f);
            Assert.That(body.Position.Y, Is.InRange(-0.25f, -0.15f));
            Run(3f);
            Assert.That(body.Position.Y, Is.EqualTo(-2.75f).Within(Tolerance));
            Assert.That(body.Position.X, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(body.Colliders[0].Collisions.Single().Subject, Is.SameAs(_space));
        }

        [Test]
        public void AnImpulseRespectsMassAndLaterMassChangesKeepTheVelocity()
        {
            var light = Falling(-2f, 1f);
            var heavy = Falling(-2f, -1f);
            heavy.Mass = 2f;
            Push(light, 1f, 0f);
            Push(heavy, 1f, 0f);
            light.Mass = 10f;
            Run(0.1f);
            Assert.That(light.Position.X, Is.EqualTo(-1.9f).Within(5e-4f));
            Assert.That(heavy.Position.X, Is.EqualTo(-1.95f).Within(5e-4f));
            Push(light, 1f, 0f);
            Run(0.1f);
            Assert.That(light.Position.X, Is.EqualTo(-1.79f).Within(1e-3f));
        }

        [Test]
        public void StoppingKeepsLaterGravityAndImpulses()
        {
            var body = Falling();
            Push(body, 2f, 0f);
            Run(0.1f);
            var moved = body.Position;
            body.LinearVelocity = Vector2.Zero;
            body.AngularVelocity = 0f;
            Run(0.1f);
            Assert.That(body.Position.X, Is.EqualTo(moved.X).Within(1e-5f));
            Assert.That(body.Position.Y, Is.LessThan(moved.Y));
            Push(body, 1f, 0f);
            Run(0.1f);
            Assert.That(body.Position.X, Is.GreaterThan(moved.X + 0.09f));
        }

        [TestCase(100f, 0f, 3.75f, float.NaN), TestCase(-100f, 0f, -3.75f, float.NaN),
            TestCase(0f, 100f, 0f, 2.75f), TestCase(0f, -100f, 0f, -2.75f)]
        public void TheWallsContainFastBodies(float x, float y, float expectedX, float expectedY)
        {
            var body = Falling();
            Push(body, x, y);
            Run(0.05f);
            Assert.That(body.Position.X, Is.EqualTo(expectedX).Within(Tolerance));
            if (!float.IsNaN(expectedY)) Assert.That(body.Position.Y, Is.EqualTo(expectedY).Within(0.01f));
        }

        [TestCase(BodyType2D.Dynamic), TestCase(BodyType2D.Kinematic)]
        public void ACommandedMoveStopsAtAnotherBodyAndCanLeave(BodyType2D type)
        {
            var mover = Actor(type, -1f);
            var other = Solid(1f);
            Move(mover, 4f, 0f);
            Assert.That(mover.Position.X, Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(Contacts(mover), Is.EqualTo(new[] { other.Subject }));
            var stopped = mover.Position.X;
            Move(mover, -0.5f, 0f);
            Assert.That(mover.Position.X, Is.EqualTo(stopped - 0.5f).Within(1e-5f));
            Assert.That(Contacts(mover), Is.Empty);
        }

        [Test]
        public void ARestingBodyCanBeMovedAlongTheFloor()
        {
            var body = Falling(0f, -2.75f);
            Run(1f);
            Move(body, 1f, 0f);
            Assert.That(body.Position.X, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void ASolidBodyIgnoresForcesButHoldsAFallingOne()
        {
            var falling = Falling(0f, 1f);
            var solid = Solid(0f, -1f);
            Push(solid, 10f, 10f);
            Run(2f);
            Assert.That(solid.Position, Is.EqualTo(new Vector2(0f, -1f)));
            Assert.That(falling.Position.Y, Is.EqualTo(-0.5f).Within(Tolerance));
            Assert.That(Contacts(falling), Is.EqualTo(new[] { solid.Subject }));
        }

        [Test]
        public void SolidBodiesReportEachOther()
        {
            var bodies = new[] { Solid(), Solid(0.1f), Solid(-0.1f) };
            Assert.That(Contacts(bodies[0]), Is.EquivalentTo(new[] { bodies[1].Subject, bodies[2].Subject }));
            _space.Refresh();
            Assert.That(bodies[1].Colliders[0].Collisions.Select(info => info.Subject),
                Is.EquivalentTo(new[] { bodies[0].Subject, bodies[2].Subject }));
        }

        [Test]
        public void ATallBodyStaysUprightOnAnOffCenterSupport()
        {
            var tall = Actor(BodyType2D.Dynamic, 0f, 1.5f, 0.5f, 1.5f);
            Actor(BodyType2D.Kinematic, 0.3f, 0f, 0.5f, 0.2f);
            Run(3f);
            Assert.That(tall.Position.X, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(tall.Position.Y, Is.EqualTo(0.85f).Within(Tolerance));
        }

        [Test]
        public void ADisabledBodyPassesEverythingAndResumesWhereItIs()
        {
            var body = Falling();
            var other = Solid(0.3f);
            Assert.That(Contacts(body), Is.Not.Empty);
            body.Enabled = false;
            _space.Refresh();
            Assert.That(Contacts(other), Is.Empty);
            Move(body, 10f, 0f);
            Run(1f);
            Assert.That(body.Position, Is.EqualTo(new Vector2(10f, 0f)));

            body.Position = Vector2.Zero;
            other.Dispose();
            body.LinearVelocity = Vector2.Zero;
            body.Enabled = true;
            Run(0.1f);
            Assert.That(body.Position.X, Is.Zero);
            Assert.That(body.Position.Y, Is.InRange(-0.06f, -0.04f));
        }

        [Test]
        public void AModeChangeStopsAndRestartsPhysics()
        {
            var body = Falling();
            Push(body, 1f, 0f);
            Run(0.1f);
            body.BodyType = BodyType2D.Kinematic;
            body.LinearVelocity = Vector2.Zero;
            var position = body.Position;
            Run(1f);
            Assert.That(body.Position, Is.EqualTo(position));
            body.BodyType = BodyType2D.Dynamic;
            Run(0.1f);
            Assert.That(body.Position.X, Is.EqualTo(position.X).Within(1e-5f));
            Assert.That(body.Position.Y, Is.LessThan(position.Y - 0.04f));
        }

        [Test]
        public void ResizingChangesContactsAndKeepsTheMass()
        {
            var body = Falling();
            var other = Solid(0.8f);
            body.Mass = 2f;
            Assert.That(Contacts(body), Is.Empty);
            Box(body).Size = new Vector2(1.2f, 0.5f);
            Assert.That(Contacts(body), Is.EqualTo(new[] { other.Subject }));
            other.Dispose();
            Push(body, 1f, 0f);
            Run(0.1f);
            Assert.That(body.Position.X, Is.EqualTo(0.05f).Within(5e-4f));
        }

        [TestCase(30), TestCase(60), TestCase(120)]
        public void TheSameStepsGiveTheSameResultHoweverTheyAreGrouped(int frequency)
        {
            var body = Falling(0f, 1.5f);
            Push(body, 1f, 0f);
            for (var frame = 0; frame < frequency / 2; frame++)
            {
                _space.Refresh();
                Run(1f / frequency);
            }
            Assert.That(body.Position.X, Is.EqualTo(0.5f).Within(1e-4f));
            // The engine integrates every step in four parts.
            Assert.That(body.Position.Y, Is.EqualTo(1.5f - 9.8f * Step * Step / 16f * 240f * 241f / 2f).Within(1e-3f));
        }

        [Test]
        public void ARotatedBoxUsesItsOrientedShape()
        {
            var car = Actor(BodyType2D.Kinematic, width: 1.2f, height: 0.3f, heading: 90f);
            Solid(0.65f);
            Assert.That(Contacts(car), Is.Empty);
            Move(car, 2f, 0f);
            Assert.That(car.Position.X, Is.EqualTo(0.25f).Within(1e-3f));
            Assert.That(car.Pose.Rotation, Is.EqualTo(90f));
        }

        [Test]
        public void ATurnStopsBeforeTheCornerEntersAndCanGoBack()
        {
            var car = Actor(BodyType2D.Kinematic, width: 1.2f, height: 0.3f);
            var wall = Actor(BodyType2D.Kinematic, 0f, 0.65f, 3f);
            Turn(car, 180f);
            var stopped = car.Pose.Rotation;
            Assert.That(stopped, Is.EqualTo(26.262f).Within(0.02f));
            Assert.That(Contacts(car), Is.EqualTo(new[] { wall.Subject }));
            Turn(car, -10f);
            Assert.That(car.Pose.Rotation, Is.EqualTo(stopped - 10f).Within(1e-3f));
        }

        [TestCase(true, false), TestCase(false, true)]
        public void ATriggerOnEitherSideLetsBodiesPassAndStillTouches(bool first, bool second)
        {
            var mover = Solid();
            var other = Solid(1f);
            Box(mover).IsTrigger = first;
            Box(other).IsTrigger = second;
            _space.Refresh();
            Move(mover, 1f, 0f);
            Assert.That(mover.Position.X, Is.EqualTo(1f));
            Assert.That(Contacts(mover), Is.EqualTo(new[] { other.Subject }));
            Move(mover, 1f, 0f);
            Assert.That(Contacts(mover), Is.Empty);
        }

        [Test]
        public void AFallingTriggerPassesAPlatformUntilItBecomesSolid()
        {
            var body = Falling(0f, 1f);
            Solid();
            Box(body).IsTrigger = true;
            Run(0.8f);
            Assert.That(body.Position.Y, Is.LessThan(-1f));
            body.BodyType = BodyType2D.Kinematic;
            Box(body).IsTrigger = false;
            body.Position = new Vector2(-1f, 0f);
            _space.Refresh();
            Move(body, 2f, 0f);
            Assert.That(body.Position.X, Is.EqualTo(-0.5f).Within(1e-3f));
        }
    }
}
