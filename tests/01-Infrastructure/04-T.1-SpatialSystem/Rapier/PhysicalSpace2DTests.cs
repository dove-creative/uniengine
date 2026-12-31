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
    public class PhysicalSpace2DTests
    {
        private const float Step = 1f / 120f;
        private PhysicalAgency2DRapier _agency;
        private PhysicalSpace2D _space;
        private readonly List<string> _log = new();


        [SetUp]
        public void SetUp()
        {
            _agency = new PhysicalAgency2DRapier();
            _space = new PhysicalSpace2D { Gravity = new Vector2(0f, -9.8f), ContactMargin = 0.0075f };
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

        private RigidbodyHandle2D Body(float x, float y, BodyType2D type = BodyType2D.Dynamic, float size = 1f,
            ColliderCallbacks<Vector2> callbacks = null, float friction = 0.6f)
        {
            var body = _space.CreateBody(new object(), type, Pose(x, y));
            body.CreateBoxCollider(new Vector2(size), callbacks).Friction = friction;
            return body;
        }

        private BoxCollider2D Floor(float top = 0f) =>
            _space.CreateBoxCollider("floor", new Vector2(100f, 1f), Pose(0f, top - 0.5f));

        private ColliderCallbacks<Vector2> Log(string name) => new(
            _ => _log.Add(name + ".CollisionEnter"), null, _ => _log.Add(name + ".CollisionExit"),
            _ => _log.Add(name + ".TriggerEnter"), null, _ => _log.Add(name + ".TriggerExit"));

        private string[] Drain()
        {
            var names = _log.ToArray();
            _log.Clear();
            return names;
        }

        private void Run(float seconds)
        {
            for (var index = 0; index < MathF.Round(seconds / Step); index++) _space.Update(Step);
        }

        private static bool Sleeps(RigidbodyHandle2D body)
        {
            var collider = (ColliderObject2DRapier)body.Colliders[0].ColliderObject;
            return collider.Source.Body.IsSleeping;
        }

        [Test]
        public void DynamicBodiesFallAndRestWhileOthersStay()
        {
            var floor = Floor();
            var falling = Body(0f, 3f);
            var kinematic = Body(5f, 3f, BodyType2D.Kinematic);
            var still = Body(10f, 3f, BodyType2D.Static);
            Run(0.5f);
            Assert.That(falling.Position.Y, Is.EqualTo(3f - 0.5f * 9.8f * 0.25f).Within(0.03f));
            Assert.That(falling.LinearVelocity.Y, Is.EqualTo(-4.9f).Within(0.01f));
            Run(3f);
            Assert.That(falling.Position.Y, Is.EqualTo(0.5f).Within(0.002f));
            Assert.That(falling.Position.X, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(falling.Pose.Rotation, Is.EqualTo(0f).Within(0.01f));
            Assert.That(falling.Colliders[0].Collisions.Single().Subject, Is.SameAs(floor.Subject));
            Assert.That((kinematic.Pose, still.Pose), Is.EqualTo((Pose(5f, 3f), Pose(10f, 3f))));
            Assert.That(Sleeps(falling), Is.True);
        }

        // Refreshing between creation and the first step must not leave the body out of the simulation.
        [Test]
        public void RefreshAndChecksBetweenChangesAndStepsLoseNothing()
        {
            var body = Body(0f, 0f);
            _space.Refresh();
            body.CastMove(Vector2.UnitX);
            Run(0.1f);
            Assert.That(body.Position.Y, Is.LessThan(-0.04f));

            body.Enabled = false;
            _space.Refresh();
            var pose = body.Pose;
            Run(0.1f);
            Assert.That(body.Pose, Is.EqualTo(pose));
            body.LinearVelocity = Vector2.Zero;
            body.Enabled = true;
            _space.Refresh();
            Run(0.1f);
            Assert.That(body.Position.Y, Is.EqualTo(pose.Position.Y - 0.049f).Within(0.006f));

            body.BodyType = BodyType2D.Static;
            _space.Refresh();
            pose = body.Pose;
            Run(0.1f);
            Assert.That(body.Pose, Is.EqualTo(pose));
            body.BodyType = BodyType2D.Dynamic;
            _space.Refresh();
            Run(0.1f);
            Assert.That(body.Position.Y, Is.LessThan(pose.Position.Y - 0.04f));
        }

        [Test]
        public void RefreshDoesNotAdvanceTime()
        {
            var body = Body(0f, 0f);
            body.LinearVelocity = new Vector2(3f, 0f);
            for (var index = 0; index < 10; index++) _space.Refresh();
            Assert.That(body.Pose, Is.EqualTo(Pose(0f)));
            Assert.That(body.LinearVelocity, Is.EqualTo(new Vector2(3f, 0f)));
        }

        [Test]
        public void MassDividesImpulsesWhateverTheShape()
        {
            var light = Body(0f, 0f, size: 0.5f);
            var heavy = Body(5f, 0f, size: 3f);
            heavy.Mass = 2f;
            light.AddForce(new Vector2(4f, 0f), ForceMode2D.Impulse);
            heavy.AddForce(new Vector2(4f, 0f), ForceMode2D.Impulse);
            Assert.That(light.LinearVelocity.X, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(heavy.LinearVelocity.X, Is.EqualTo(2f).Within(1e-4f));

            ((BoxCollider2D)heavy.Colliders[0]).Size = new Vector2(1f);
            heavy.CreateCircleCollider(1f);
            heavy.AddForce(new Vector2(4f, 0f), ForceMode2D.Impulse);
            Assert.That(heavy.LinearVelocity.X, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(heavy.Mass, Is.EqualTo(2f));
        }

        [Test]
        public void ForceActsForOneStepOnly()
        {
            _space.Gravity = Vector2.Zero;
            var body = Body(0f, 0f);
            body.Mass = 2f;
            body.AddForce(new Vector2(12f, 0f));
            body.AddForce(new Vector2(12f, 0f));
            Assert.That(body.LinearVelocity, Is.EqualTo(Vector2.Zero));
            _space.Refresh();
            Assert.That(body.LinearVelocity, Is.EqualTo(Vector2.Zero));
            _space.Update(Step);
            Assert.That(body.LinearVelocity.X, Is.EqualTo(12f * Step).Within(1e-5f));
            Run(0.1f);
            Assert.That(body.LinearVelocity.X, Is.EqualTo(12f * Step).Within(1e-5f));
        }

        [Test]
        public void GravityAndItsScaleApplyPerBodyAndWakeRestingBodies()
        {
            var full = Body(0f, 0f);
            var half = Body(5f, 0f);
            var none = Body(10f, 0f);
            half.GravityScale = 0.5f;
            none.GravityScale = 0f;
            Run(0.2f);
            Assert.That(half.Position.Y, Is.EqualTo(full.Position.Y / 2f).Within(1e-4f));
            Assert.That(none.Position.Y, Is.Zero);
            Run(2f);
            Assert.That(Sleeps(none), Is.True);
            none.GravityScale = 1f;
            Run(0.2f);
            Assert.That(none.Position.Y, Is.EqualTo(-0.2f).Within(0.01f));

            var resting = Body(20f, 100f);
            resting.LinearVelocity = Vector2.Zero;
            _space.Gravity = Vector2.Zero;
            Run(2f);
            Assert.That(Sleeps(resting), Is.True);
            _space.Gravity = new Vector2(2f, 0f);
            Run(0.5f);
            Assert.That(resting.LinearVelocity.X, Is.EqualTo(1f).Within(0.02f));
        }

        [TestCase("move"), TestCase("disable"), TestCase("trigger"), TestCase("mask"), TestCase("resize"),
            TestCase("dispose"), TestCase("body")]
        public void RestingBodiesFallWhenTheirSupportGoes(string change)
        {
            var floor = change == "body" ? null : Floor();
            var support = change == "body" ? Body(0f, -0.5f, BodyType2D.Kinematic) : null;
            var body = Body(0f, 0.5f);
            Run(2f);
            Assert.That(Sleeps(body), Is.True);
            switch (change)
            {
                case "move": floor.Pose = Pose(0f, -20f); break;
                case "disable": floor.Enabled = false; break;
                case "trigger": floor.IsTrigger = true; break;
                case "mask": floor.Masks = 0U; break;
                case "resize": floor.Size = new Vector2(0.1f, 0.1f); break;
                case "dispose": floor.Dispose(); break;
                default: support.Position = new Vector2(50f, 0f); break;
            }
            _space.Refresh();
            Run(0.5f);
            Assert.That(body.Position.Y, Is.LessThan(0.1f));
        }

        // The engine keeps old contact points for a new shape, so resizing is checked on touching colliders.
        [TestCase("floor"), TestCase("box"), TestCase("both"), TestCase("twice"), TestCase("offset")]
        public void NewShapesReplaceTheContactsOfTouchingColliders(string change)
        {
            var floor = Floor();
            var body = Body(0f, 0.5f);
            var box = (BoxCollider2D)body.Colliders[0];
            Run(2f);
            var top = 0f;
            var half = 0.5f;
            if (change == "floor" || change == "both") { floor.Size = new Vector2(100f, 0.4f); top = -0.3f; }
            if (change == "box" || change == "both") { box.Size = new Vector2(0.4f); half = 0.2f; }
            if (change == "twice")
            {
                box.Size = new Vector2(3f);
                box.Size = new Vector2(0.4f);
                half = 0.2f;
            }
            if (change == "offset") { box.Offset = new Vector2(0f, 0.25f); half = 0.25f; }
            Run(2f);
            Assert.That(body.Position.Y, Is.EqualTo(top + half).Within(0.005f));
            Assert.That(box.CastRotate(0.5f).Fraction, Is.LessThan(0.1f));

            box.Size = new Vector2(0.1f);
            box.Offset = Vector2.Zero;
            _space.Refresh();
            Assert.That(box.Collisions, Is.Empty);
        }

        [Test]
        public void KinematicBodiesFollowTheirVelocityAndIgnoreForces()
        {
            var platform = Body(0f, 0f, BodyType2D.Kinematic);
            var rider = Body(0f, 1f);
            platform.AddForce(new Vector2(100f, 100f), ForceMode2D.Impulse);
            platform.AddForce(new Vector2(100f, 100f));
            Assert.That(platform.LinearVelocity, Is.EqualTo(Vector2.Zero));
            Run(0.5f);
            platform.LinearVelocity = new Vector2(0f, 1f);
            Run(1f);
            Assert.That(platform.Position.Y, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(rider.Position.Y, Is.EqualTo(2f).Within(0.02f));
        }

        [Test]
        public void ContactPointsUseThePosesAfterTheStep()
        {
            Floor();
            var body = Body(0f, 0.6f);
            body.FreezeRotation = true;
            body.LinearVelocity = new Vector2(8f, -4f);
            var seen = 0;
            for (var index = 0; index < 60; index++)
            {
                _space.Update(1f / 60f);
                foreach (var point in body.Colliders[0].Collisions.SelectMany(info => info.ContactPoints))
                {
                    seen++;
                    Assert.That(MathF.Abs(point.Position.X - body.Position.X), Is.LessThan(0.505f));
                    Assert.That(point.Normal.Y, Is.EqualTo(1f).Within(1e-3f));
                }
            }
            Assert.That(seen, Is.GreaterThan(20));
        }

        [Test]
        public void QueriesSeeMovedBodiesRightAfterTheUpdate()
        {
            _space.Gravity = Vector2.Zero;
            var body = Body(0f, 0f);
            body.LinearVelocity = new Vector2(300f, 0f);
            for (var index = 0; index < 5; index++)
            {
                _space.Update(1f / 60f);
                var x = body.Position.X;
                Assert.That(x, Is.EqualTo(5f * (index + 1)).Within(0.01f));
                Assert.That(_space.OverlapPoint(new Vector2(x + 0.4f, 0f)), Is.EqualTo(body.Colliders));
                Assert.That(_space.Raycast(new Vector2(x, 5f), -Vector2.UnitY, out var hit), Is.True);
                Assert.That(hit.Distance, Is.EqualTo(4.5f).Within(1e-3f));
            }
        }

        [Test]
        public void FrozenBodiesStayUprightAndOthersTurnWithTheirShape()
        {
            _space.Gravity = Vector2.Zero;
            var free = Body(0f, 0f);
            free.AngularVelocity = 90f;
            Assert.That(free.AngularVelocity, Is.EqualTo(90f).Within(1e-3f));
            Run(5f);
            Assert.That(free.Pose.Rotation, Is.EqualTo(450f).Within(0.5f));
            free.FreezeRotation = true;
            free.AngularVelocity = 0f;
            var rotation = free.Pose.Rotation;
            var bullet = Body(-5f, 0.4f);
            bullet.LinearVelocity = new Vector2(10f, 0f);
            Run(1f);
            Assert.That(free.Pose.Rotation, Is.EqualTo(rotation).Within(1e-3f));
            Assert.That(free.LinearVelocity.X, Is.GreaterThan(1f));

            var hit = Body(0f, 50f);
            var other = Body(-5f, 50.4f);
            other.LinearVelocity = new Vector2(10f, 0f);
            Run(1f);
            Assert.That(MathF.Abs(hit.Pose.Rotation), Is.GreaterThan(5f));
        }

        [Test]
        public void FastBodiesStopAtStillCollidersAndWithContinuousDetectionAtMovingOnes()
        {
            _space.Gravity = Vector2.Zero;
            var gate = _space.CreateBody(new object(), BodyType2D.Kinematic, Pose(5f));
            gate.CreateBoxCollider(new Vector2(0.05f, 10f));
            _space.CreateBoxCollider(new object(), new Vector2(0.05f, 10f), Pose(5f, 20f));
            var still = Body(0f, 20f, size: 0.2f);
            still.LinearVelocity = new Vector2(220f, 0f);
            var passing = Body(0f, -2f, size: 0.2f);
            var stopped = Body(0f, 2f, size: 0.2f);
            stopped.ContinuousDetection = true;
            passing.LinearVelocity = stopped.LinearVelocity = new Vector2(220f, 0f);
            Run(0.1f);
            Assert.That(passing.Position.X, Is.GreaterThan(6f));
            Assert.That(stopped.Position.X, Is.LessThan(4.9f));
            Assert.That(still.Position.X, Is.LessThan(4.9f));
        }

        // A body is fast when it moves more than half of its own thickness in a step, whatever size it had before.
        [TestCase("box", 0.05f)]
        [TestCase("circle", 0.05f)]
        [TestCase("capsule", 0.05f)]
        [TestCase("shrunk", 0.05f)]
        [TestCase("box", 0.5f)]
        [TestCase("circle", 0.5f)]
        public void SmallBodiesNeverPassStillWalls(string shape, float thickness)
        {
            _space.Gravity = Vector2.Zero;
            _space.CreateBoxCollider(new object(), new Vector2(thickness, 200f), Pose(5f + thickness * 0.5f));
            var bodies = new List<(RigidbodyHandle2D Body, float Speed)>();
            for (var speed = 5f; speed <= 60f; speed += 2.5f)
            {
                for (var start = 0; start < 4; start++)
                {
                    var body = _space.CreateBody(new object(), BodyType2D.Dynamic,
                        Pose(start * 0.05f, bodies.Count - 45f));
                    if (shape == "circle") body.CreateCircleCollider(0.1f);
                    else if (shape == "capsule") body.CreateCapsuleCollider(new Vector2(0.2f, 0.4f));
                    else if (shape == "box") body.CreateBoxCollider(new Vector2(0.2f));
                    else body.CreateBoxCollider(new Vector2(0.8f)).Size = new Vector2(0.2f);
                    body.LinearVelocity = new Vector2(speed, 0f);
                    bodies.Add((body, speed));
                }
            }

            Run(1.2f);
            foreach (var (body, speed) in bodies) Assert.That(body.Position.X, Is.LessThan(4.95f), $"{speed}");
        }

        [Test]
        public void FrictionSlowsSlidingBodies()
        {
            var floor = Floor();
            floor.Friction = 0f;
            Assert.That(floor.Friction, Is.Zero);
            var smooth = Body(0f, 0.5f, friction: 0f);
            var rough = Body(0f, 1.5f);
            rough.Dispose();
            smooth.LinearVelocity = new Vector2(2f, 0f);
            Run(1f);
            Assert.That(smooth.LinearVelocity.X, Is.EqualTo(2f).Within(1e-3f));
            floor.Friction = 0.6f;
            smooth.Colliders[0].Friction = 0.6f;
            Run(1f);
            Assert.That(smooth.LinearVelocity.X, Is.EqualTo(0f).Within(1e-3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => floor.Friction = -1f);
        }

        [Test]
        public void SettingTheSameValuesLetsBodiesSleep()
        {
            Floor();
            var body = Body(0f, 0.5f);
            for (var index = 0; index < 300; index++)
            {
                body.GravityScale = 1f;
                body.Mass = 1f;
                body.Enabled = true;
                body.BodyType = BodyType2D.Dynamic;
                body.Colliders[0].Friction = 0.6f;
                _space.Update(Step);
            }
            Assert.That(Sleeps(body), Is.True);
            body.WakeUp();
            Assert.That(Sleeps(body), Is.False);
        }

        [Test]
        public void AStackSleepsAndWakesAsAWhole()
        {
            Floor();
            var boxes = Enumerable.Range(0, 5).Select(index =>
            {
                _space.Refresh();
                return Body(0f, 0.5f + index);
            }).ToArray();
            for (var index = 0; index < 400; index++) { _space.Refresh(); _space.Update(Step); }
            Assert.That(boxes.All(Sleeps), Is.True);
            Assert.That(boxes[4].Position.Y, Is.EqualTo(4.5f).Within(0.02f));
            boxes[0].Dispose();
            for (var index = 0; index < 120; index++) { _space.Refresh(); _space.Update(Step); }
            Assert.That(boxes[4].Position.Y, Is.EqualTo(3.5f).Within(0.05f));
        }

        // Changes, checks and steps in any order. Observing the world between steps once broke the engine's own state.
        [TestCase(0), TestCase(1), TestCase(2)]
        public void AnyOrderOfChangesChecksAndStepsKeepsTheWorldRunning(int seed)
        {
            var random = new Random(seed);
            float Range(float from, float to) => from + (float)random.NextDouble() * (to - from);
            for (var index = 0; index < 60; index++)
                _space.CreateBoxCollider(new object(), new Vector2(0.5f), Pose(index * 0.5f - 15f, -0.25f));
            var ground = _space.CreateTileCollider("ground", new Vector2(0.4f), Array.Empty<Vector2Int>());
            _space.SetBounds(new SpatialBounds<Vector2>(new Vector2(-15f, -5f), new Vector2(15f, 20f)),
                SpatialBoundsMode.Physical);
            var rocks = _space.CreateCompositeCollider("rocks", Array.Empty<CompositePart2D>());
            var bodies = new List<RigidbodyHandle2D>();
            var held = new Dictionary<RigidbodyHandle2D, Vector2>();
            CompositePart2D[] Parts(int count, float reach) => Enumerable.Range(0, count).Select(index =>
            {
                var place = new Vector2(Range(-reach, reach), Range(-0.3f, 0.3f));
                return (index % 4) switch
                {
                    0 => CompositePart2D.Box(new Vector2(Range(0.1f, 0.6f)), place, Range(0f, 90f)),
                    1 => CompositePart2D.Circle(Range(0.1f, 0.3f), place),
                    2 => CompositePart2D.Polygon(place, place + new Vector2(0.4f, 0f), place + new Vector2(0f, 0.4f)),
                    _ => CompositePart2D.Capsule(new Vector2(0.2f, 0.6f), default, place, Range(0f, 90f)),
                };
            }).ToArray();

            for (var turn = 0; turn < 3000; turn++)
            {
                if (bodies.Count < 40)
                {
                    var created = Body(Range(-14f, 14f), Range(0.5f, 10f), size: Range(0.2f, 0.8f));
                    created.FreezeRotation = random.Next(2) == 0;
                    if (random.Next(2) == 0) created.CreateCircleCollider(Range(0.1f, 0.4f));
                    if (random.Next(3) == 0) created.CreateCapsuleCollider(new Vector2(0.2f, 0.7f));
                    if (random.Next(2) == 0) created.CreateCompositeCollider(Parts(random.Next(5), 0.3f));
                    bodies.Add(created);
                }

                var body = bodies[random.Next(bodies.Count)];
                var box = (BoxCollider2D)body.Colliders[0];
                var small = new Vector2(Range(-1f, 1f), Range(-1f, 1f));
                switch (random.Next(19))
                {
                    case 0: body.Dispose(); bodies.Remove(body); break;
                    case 1: body.Enabled = !body.Enabled; break;
                    case 2: body.BodyType = (BodyType2D)random.Next(3); break;
                    case 3: box.Size = new Vector2(Range(0.2f, 0.8f), Range(0.2f, 0.8f)); break;
                    case 4: box.IsTrigger = !box.IsTrigger; break;
                    case 5: box.Masks = random.Next(3) == 0 ? 0U : uint.MaxValue; break;
                    case 6: body.AddForce(small * 5f, ForceMode2D.Impulse); break;
                    case 7: body.LinearVelocity = small * 10f; break;
                    case 8: body.Position += small * body.CastMove(small).Fraction; break;
                    case 9: body.CastRotate(small.X * 90f); break;
                    case 10: _space.OverlapCollider(box, 0.01f); break;
                    case 11: box.Offset = small * 0.2f; break;
                    case 12:
                        ground.Cells = Enumerable.Range(0, random.Next(200))
                            .Select(_ => new Vector2Int(random.Next(-35, 35), random.Next(0, 12))).ToArray();
                        break;
                    case 13: ground.Pose = Pose(small.X, small.Y, small.X * 10f); break;
                    case 14: rocks.Parts = Parts(random.Next(40), 14f); break;
                    case 15: rocks.Pose = Pose(small.X, small.Y + 1f, small.X * 10f); break;
                    case 16:
                        foreach (var composite in body.Colliders.OfType<CompositeCollider2D>())
                            composite.Parts = Parts(random.Next(5), 0.3f);
                        break;
                    default: _space.Refresh(); break;
                }

                if (random.Next(2) != 0) continue;
                held.Clear();
                foreach (var other in bodies)
                {
                    if (!other.Enabled || other.BodyType == BodyType2D.Static) held.Add(other, other.Position);
                }

                _space.Update(Step);
                foreach (var pair in held) Assert.That(pair.Key.Position, Is.EqualTo(pair.Value), $"{turn}");
                foreach (var other in bodies)
                {
                    Assert.That(other.IsConnected, Is.True, $"{turn}");
                    Assert.That(float.IsNaN(other.Position.X + other.Position.Y + other.Pose.Rotation), Is.False);
                }
            }

            Assert.That(_agency.RigidbodyObjects, Has.Count.EqualTo(bodies.Count));
            Assert.That(_agency.ColliderObjects, Has.Count.EqualTo(bodies.Sum(body => body.Colliders.Count) + 66));
        }

        [Test]
        public void PosesAreReadBackExactlyAndCollidersFollowTheBody()
        {
            var body = _space.CreateBody("car", BodyType2D.Kinematic, Pose(1.1f, 2.2f, 400.3f));
            var arm = body.CreateBoxCollider(new Vector2(2f, 0.2f));
            arm.Offset = new Vector2(2f, 0f);
            Assert.That(body.Pose, Is.EqualTo(Pose(1.1f, 2.2f, 400.3f)));
            Run(0.1f);
            Assert.That(body.Pose, Is.EqualTo(Pose(1.1f, 2.2f, 400.3f)));
            body.Pose = Pose(0f, 0f, 90f);
            Assert.That(arm.Pose, Is.EqualTo(body.Pose));
            Assert.That(arm.AttachedRigidbody, Is.SameAs(body));
            Assert.That(arm.Subject, Is.EqualTo("car"));
            _space.Refresh();
            Assert.That(_space.OverlapPoint(new Vector2(0f, 2.9f)), Is.EqualTo(new[] { arm }));
            Assert.That(_space.OverlapPoint(new Vector2(2.9f, 0f)), Is.Empty);
            body.Position = new Vector2(10f, 0f);
            Assert.That(body.Pose, Is.EqualTo(Pose(10f, 0f, 90f)));
            Assert.Throws<InvalidOperationException>(() => arm.Pose = Pose(0f));
            Assert.That(arm.IsConnected, Is.True);
        }

        [Test]
        public void BodyChecksCoverEveryColliderButItsOwnAndTriggers()
        {
            var body = _space.CreateBody(new object(), BodyType2D.Dynamic, Pose(0f));
            var core = body.CreateBoxCollider(Vector2.One);
            var arm = body.CreateBoxCollider(new Vector2(1f, 0.2f));
            arm.Offset = new Vector2(0.9f, 0f);
            var sensor = body.CreateBoxCollider(new Vector2(6f, 6f));
            sensor.IsTrigger = true;
            var wall = _space.CreateBoxCollider(new object(), new Vector2(1f, 10f), Pose(5f));
            _space.Refresh();
            var move = body.CastMove(new Vector2(10f, 0f));
            Assert.That(move.Collider, Is.SameAs(wall));
            Assert.That(move.Fraction * 10f, Is.EqualTo(3.1f).Within(1e-3f));
            Assert.That(core.CastMove(new Vector2(10f, 0f)).Fraction * 10f, Is.EqualTo(4f).Within(1e-3f));
            Assert.That(_space.OverlapCollider(core, 0.1f), Is.Empty);

            arm.Enabled = false;
            _space.Refresh();
            Assert.That(body.CastMove(new Vector2(10f, 0f)).Fraction * 10f, Is.EqualTo(4f).Within(1e-3f));
            arm.Enabled = true;
            _space.Refresh();
            var post = _space.CreateBoxCollider(new object(), new Vector2(0.2f, 0.2f), Pose(0f, 1.2f));
            var turn = body.CastRotate(180f);
            Assert.That(turn.Collider, Is.SameAs(post));
            Assert.That(turn.Fraction * 180f, Is.InRange(75f, 86f));
            Assert.That(body.Pose, Is.EqualTo(Pose(0f)));
        }

        [Test]
        public void DisablingABodyEndsItsContactsAndHidesItFromQueries()
        {
            _space.Gravity = Vector2.Zero;
            var body = Body(0f, 0f, callbacks: Log("A"));
            _space.CreateBoxCollider(new object(), Vector2.One, Pose(0.8f), Log("B"));
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionEnter", "B.CollisionEnter" }));
            body.Enabled = false;
            Assert.That(body.Enabled, Is.False);
            Assert.That(_space.OverlapPoint(Vector2.Zero), Is.Not.Empty);
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionExit", "B.CollisionExit" }));
            Assert.That(_space.OverlapPoint(Vector2.Zero), Is.Empty);
            Assert.That(body.CastMove(new Vector2(5f, 0f)).IsBlocked, Is.False);
            _space.Update(Step);
            Assert.That(Drain(), Is.Empty);
            body.Enabled = true;
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionEnter", "B.CollisionEnter" }));
        }

        [TestCase(BodyType2D.Kinematic), TestCase(BodyType2D.Static), TestCase(BodyType2D.Dynamic)]
        public void EveryPairOfBodyTypesReportsContacts(BodyType2D type)
        {
            _space.Gravity = Vector2.Zero;
            Body(0f, 0f, type, callbacks: Log("A"));
            var others = new[] { BodyType2D.Kinematic, BodyType2D.Static, BodyType2D.Dynamic };
            foreach (var other in others)
            {
                var body = Body(0.9f, 0f, other, callbacks: Log("B"));
                _space.Refresh();
                Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionEnter", "B.CollisionEnter" }), $"{other}");
                body.Position = new Vector2(20f, 0f);
                _space.Refresh();
                Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionExit", "B.CollisionExit" }), $"{other}");
                body.Dispose();
            }
        }

        [Test]
        public void DisposingABodyDisposesEvenDisabledColliders()
        {
            var body = _space.CreateBody(new object());
            var disposed = 0;
            var callbacks = new ColliderCallbacks<Vector2>(disposed: () => disposed++);
            var first = body.CreateBoxCollider(Vector2.One, callbacks);
            var second = body.CreateCircleCollider(1f, callbacks);
            var third = body.CreateCapsuleCollider(new Vector2(1f, 2f), callbacks: callbacks);
            second.Enabled = false;
            _space.Refresh();
            third.Dispose();
            Assert.That(body.Colliders, Is.EqualTo(new ColliderHandle2D[] { first, second }));
            Assert.That(_agency.RigidbodyObjects, Has.Count.EqualTo(1));
            Assert.That(body.RigidbodyObject.Handle, Is.SameAs(body));
            body.Dispose();
            body.Dispose();
            Assert.That(disposed, Is.EqualTo(3));
            Assert.That((first.IsDisposed, second.IsDisposed), Is.EqualTo((true, true)));
            Assert.That(_space.Rigidbodies, Is.Empty);
            Assert.That(_agency.RigidbodyObjects, Is.Empty);
            Assert.That(_agency.ColliderObjects, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => body.AddForce(Vector2.One));
            Assert.Throws<ObjectDisposedException>(() => body.CreateBoxCollider(Vector2.One));
            _space.Update(Step);
        }

        [Test]
        public void BodiesMadeBeforeTheConnectionStartWithTheirReservedValues()
        {
            using var agency = new PhysicalAgency2DRapier();
            using var space = new PhysicalSpace2D { Gravity = new Vector2(0f, -4f) };
            var body = space.CreateBody("early", pose: Pose(1f, 2f, 3f));
            var collider = body.CreateBoxCollider(Vector2.One);
            body.Mass = 4f;
            body.LinearVelocity = new Vector2(1f, 0f);
            Assert.That((body.Pose, body.Mass, body.GravityScale, body.Enabled, collider.Pose),
                Is.EqualTo((Pose(1f, 2f, 3f), 4f, 1f, true, Pose(1f, 2f, 3f))));
            Assert.That(body.CastMove(Vector2.One).IsBlocked, Is.False);
            Assert.Throws<InvalidOperationException>(() => body.AddForce(Vector2.One));
            space.Update(Step);

            space.Connect(agency);
            Assert.That((body.IsConnected, collider.IsConnected), Is.EqualTo((true, true)));
            body.AddForce(new Vector2(4f, 0f), ForceMode2D.Impulse);
            Assert.That(body.LinearVelocity.X, Is.EqualTo(2f).Within(1e-4f));
            for (var index = 0; index < 120; index++) space.Update(Step);
            Assert.That(body.Position.X, Is.EqualTo(3f).Within(0.01f));
            Assert.That(body.LinearVelocity.Y, Is.EqualTo(-4f).Within(0.01f));
        }

        [Test]
        public void LosingTheAgencyDisconnectsBodiesAndDisposingTheSpaceDisposesThem()
        {
            var agency = new PhysicalAgency2DRapier();
            var space = new PhysicalSpace2D();
            space.Connect(agency);
            var body = space.CreateBody(new object());
            var collider = body.CreateBoxCollider(Vector2.One);
            space.Update(Step);
            agency.Dispose();
            Assert.That((body.IsValid, body.IsConnected, collider.IsConnected), Is.EqualTo((true, false, false)));
            Assert.Throws<InvalidOperationException>(() => _ = body.Pose);
            Assert.Throws<InvalidOperationException>(() => body.WakeUp());
            space.Update(Step);
            space.Dispose();
            Assert.That((body.IsDisposed, collider.IsDisposed), Is.EqualTo((true, true)));
        }

        [Test]
        public void OnlyPhysicalAgenciesConnectAndOnlyPhysicalSpacesHaveFriction()
        {
            using var agency = new CollisionAgency2DRapier();
            using var space = new PhysicalSpace2D();
            Assert.Throws<ArgumentException>(() => space.Connect(agency));
            using var plain = new CollisionSpace2D();
            plain.Connect(agency);
            var collider = plain.CreateBoxCollider(new object(), Vector2.One);
            Assert.That(collider.AttachedRigidbody, Is.Null);
            Assert.Throws<NotSupportedException>(() => _ = collider.Friction);
            Assert.Throws<NotSupportedException>(() => collider.Friction = 1f);
        }

        [Test]
        public void InvalidValuesAreRejectedAndKeepTheOldOnes()
        {
            var body = Body(0f, 0f);
            foreach (var mass in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.Epsilon })
                Assert.Throws<ArgumentOutOfRangeException>(() => body.Mass = mass);
            Assert.Throws<ArgumentOutOfRangeException>(() => body.GravityScale = float.NaN);
            Assert.Throws<ArgumentOutOfRangeException>(() => body.LinearVelocity = new Vector2(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => body.AngularVelocity = float.PositiveInfinity);
            Assert.Throws<ArgumentOutOfRangeException>(() => body.AddForce(new Vector2(float.NaN, 0f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => body.BodyType = (BodyType2D)9);
            Assert.Throws<ArgumentOutOfRangeException>(() => _space.Gravity = new Vector2(float.NaN));
            Assert.Throws<ArgumentNullException>(() => _space.CreateBody(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => _space.Update(0f));
            Assert.That((body.Mass, body.IsConnected, _space.Rigidbodies.Count), Is.EqualTo((1f, true, 1)));
        }

        [TestCase(1e-25f), TestCase(float.Epsilon), TestCase(-1e-25f), TestCase(1e10f)]
        public void VanishingAndLargeValuesAreAccepted(float value)
        {
            var body = Body(0f, 0f);
            _space.Gravity = new Vector2(value, value);
            body.GravityScale = value;
            body.LinearVelocity = new Vector2(value, -value);
            body.AngularVelocity = value;
            body.AddForce(new Vector2(value, value));
            body.AddForce(new Vector2(value, value), ForceMode2D.Impulse);
            _space.Refresh();
            body.CastMove(new Vector2(value, value));
            body.CastRotate(value);
            for (var index = 0; index < 5; index++) _space.Update(Step);
            Assert.That(float.IsNaN(body.Position.X + body.Pose.Rotation), Is.False);
            Assert.That(body.IsConnected, Is.True);
        }

        [TestCase(1e30f), TestCase(float.MaxValue)]
        public void ExtremeValuesDoNotBreakOtherBodies(float value)
        {
            Floor();
            var other = Body(0f, 0.5f);
            var body = Body(5f, 50f);
            var messages = new List<string>();
            void Try(string name, Action action)
            {
                try { action(); }
                catch (Exception exception) { messages.Add($"{name}: {exception}"); }
            }
            Try("velocity", () => body.LinearVelocity = new Vector2(value, value));
            Try("angular", () => body.AngularVelocity = value);
            Try("force", () => body.AddForce(new Vector2(value, value)));
            Try("impulse", () => body.AddForce(new Vector2(value, value), ForceMode2D.Impulse));
            for (var index = 0; index < 60; index++) Try("update", () => _space.Update(Step));
            Assert.That(messages, Is.Empty);
            Assert.That(float.IsNaN(body.Position.X + body.LinearVelocity.X), Is.False);
            Assert.That(other.Position.Y, Is.EqualTo(0.5f).Within(0.01f));
        }
    }
}
