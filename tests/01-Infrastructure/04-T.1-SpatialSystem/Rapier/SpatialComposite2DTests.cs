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
    public class SpatialComposite2DTests
    {
        private const float Step = 1f / 120f;
        private const float Margin = 0.0075f;
        private PhysicalAgency2DRapier _agency;
        private PhysicalSpace2D _space;
        private readonly List<string> _log = new();


        [SetUp]
        public void SetUp()
        {
            _agency = new PhysicalAgency2DRapier();
            _space = new PhysicalSpace2D { Gravity = new Vector2(0f, -9.8f), ContactMargin = Margin };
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
        private static CompositePart2D Box(float width, float height, float x = 0f, float y = 0f, float degrees = 0f) =>
            CompositePart2D.Box(new Vector2(width, height), new Vector2(x, y), degrees);

        // Boxes side by side with the top at zero, from the first number to the last times the width.
        private static CompositePart2D[] Row(int first, int last, float width = 0.5f) =>
            Enumerable.Range(first, last - first).Select(x => Box(width, 0.5f, (x + 0.5f) * width, -0.25f)).ToArray();

        private CompositeCollider2D Ground(params CompositePart2D[] more)
        {
            var ground = _space.CreateCompositeCollider("ground", Row(-20, 60).Concat(more));
            ground.Friction = 0f;
            return ground;
        }

        private ColliderCallbacks<Vector2> Log(string name) => new(
            _ => _log.Add(name + ".Enter"), null, _ => _log.Add(name + ".Exit"));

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

        private RigidbodyHandle2D Faller(string shape, float x, float y, float friction = 0f)
        {
            var body = _space.CreateBody("body", BodyType2D.Dynamic, Pose(x, y));
            body.FreezeRotation = true;
            ColliderHandle2D collider = shape switch
            {
                "box" => body.CreateBoxCollider(Vector2.One),
                "circle" => body.CreateCircleCollider(0.5f),
                "capsule" => body.CreateCapsuleCollider(new Vector2(0.6f, 1f)),
                "boxes" => body.CreateCompositeCollider(new[]
                {
                    Box(0.5f, 1f, -0.25f), Box(0.5f, 0.5f, 0.25f, -0.25f), Box(0.5f, 0.5f, 0.25f, 0.25f),
                }),
                "person" => body.CreateCompositeCollider(new[]
                {
                    CompositePart2D.Circle(0.2f, new Vector2(0f, 0.3f)), Box(0.3f, 0.4f),
                    CompositePart2D.Capsule(new Vector2(0.15f, 0.5f), offset: new Vector2(-0.075f, -0.25f)),
                    CompositePart2D.Capsule(new Vector2(0.15f, 0.5f), offset: new Vector2(0.075f, -0.25f)),
                }),
                _ => throw new ArgumentOutOfRangeException(nameof(shape)),
            };
            collider.Friction = friction;
            return body;
        }

        [Test]
        public void SlidingBodiesNeverCatchTheSeams(
            [Values("box", "circle", "capsule", "boxes", "person")] string shape, [Values(1f, 3f, 8f)] float speed)
        {
            Ground();
            var body = Faller(shape, 0f, 0.5f);
            Run(0.5f);
            body.LinearVelocity = new Vector2(speed, 0f);
            for (var index = 1; index <= 240; index++)
            {
                _space.Update(Step);
                Assert.That(body.LinearVelocity.X, Is.EqualTo(speed).Within(speed * 1e-3f), $"{index}");
                Assert.That(body.Position.Y, Is.EqualTo(0.5f).Within(0.003f), $"{index}");
            }
            Assert.That(body.Position.X, Is.EqualTo(speed * 2f).Within(0.01f));
        }

        // Floors of boxes side by side, boxes that overlap, triangles and slabs, turned with the gravity and far away.
        [Test]
        public void FloorsOfAnyPartsAreSmooth([Range(0, 15)] int seed)
        {
            var random = new Random(seed);
            float Range(float from, float to) => from + (float)random.NextDouble() * (to - from);
            var (width, degrees) = (Range(0.1f, 1f), seed < 4 ? 90f * seed : Range(-180f, 180f));
            var (sin, cos) = (MathF.Sin(degrees * MathF.PI / 180f), MathF.Cos(degrees * MathF.PI / 180f));
            Vector2 Turn(Vector2 point) =>
                new(point.X * cos - point.Y * sin, point.X * sin + point.Y * cos);
            Vector2 Back(Vector2 point) => new(point.X * cos + point.Y * sin, point.Y * cos - point.X * sin);

            CompositePart2D Part(int index)
            {
                var left = -3f + index * width;
                Vector2 At(float along, float y) => new(left + along * width, y);
                return (seed % 4) switch
                {
                    0 => Box(width, 0.5f, left + width * 0.5f, -0.25f),
                    1 => Box(width * 1.3f, 0.5f, left + width * 0.5f, -0.25f),
                    2 => index % 2 == 0
                        ? CompositePart2D.Polygon(At(0f, 0f), At(1f, -0.5f), At(2f, 0f))
                        : CompositePart2D.Polygon(At(0f, -0.5f), At(1f, 0f), At(2f, -0.5f)),
                    _ => CompositePart2D.Polygon(At(0f, -0.5f), At(1f, -0.5f), At(1f, 0f), At(0f, 0f)),
                };
            }

            var center = Turn(new Vector2(Range(-1f, 1f), Range(-1f, 1f))) * (seed % 3 * 50f);
            _space.Gravity = Turn(_space.Gravity);
            var exits = 0;
            _space.CreateCompositeCollider("floor", Enumerable.Range(0, (int)(26f / width)).Select(Part),
                new Transform2D(center, degrees), new ColliderCallbacks<Vector2>(null, null, _ => exits++))
                .Friction = 0f;
            var bodies = Enumerable.Range(0, 24).Select(index =>
            {
                // As wide as some parts of the floor, or of any width.
                var size = MathF.Max(0.1f, index % 2 == 0 ? width * random.Next(1, 4) : Range(0.1f, 1.2f));
                var speed = Range(0.5f, 8f);
                var body = _space.CreateBody("body", BodyType2D.Dynamic,
                    new Transform2D(center + Turn(new Vector2(0f, size * 0.5f + 5e-4f)), degrees));
                body.FreezeRotation = true;
                ColliderHandle2D collider = (index % 5) switch
                {
                    0 => body.CreateBoxCollider(new Vector2(size), null, 2U, 1U),
                    1 => body.CreateCircleCollider(size * 0.5f, null, 2U, 1U),
                    2 => body.CreateCapsuleCollider(new Vector2(size * 0.6f, size), layers: 2U, masks: 1U),
                    3 => body.CreateCompositeCollider(new[]
                    {
                        Box(size, size * 0.5f, 0f, size * -0.25f), Box(size * 0.5f, size * 0.5f, 0f, size * 0.25f),
                    }, null, 2U, 1U),
                    _ => body.CreateCompositeCollider(new[]
                    {
                        CompositePart2D.Polygon(new Vector2(-size, -size) * 0.5f, new Vector2(size, -size) * 0.5f,
                            new Vector2(size, size) * 0.5f),
                        CompositePart2D.Polygon(new Vector2(-size, -size) * 0.5f, new Vector2(size, size) * 0.5f,
                            new Vector2(-size, size) * 0.5f),
                    }, null, 2U, 1U),
                };
                collider.Friction = 0f;
                body.LinearVelocity = Turn(new Vector2(speed, 0f));
                return (Body: body, Speed: speed, Size: size);
            }).ToArray();

            for (var step = 0; step < 300; step++)
            {
                _space.Update(Step);
                for (var index = 0; index < bodies.Length; index++)
                {
                    var (body, speed, size) = bodies[index];
                    var label = $"{seed} {step} {index} width {width} size {size}";
                    Assert.That(Back(body.LinearVelocity).X, Is.EqualTo(speed).Within(speed * 0.01f), label);
                    Assert.That(Back(body.Position - center).Y - size * 0.5f, Is.EqualTo(0f).Within(0.006f), label);
                }
            }
            Assert.That(exits, Is.Zero);
        }

        // Every part alone on one body, against the parts of the obstacles alone, has to give the same answers.
        [Test]
        public void ChecksAndQueriesAgreeWithSeparateColliders([Range(0, 7)] int seed)
        {
            using var agency = new PhysicalAgency2DRapier();
            using var single = new PhysicalSpace2D { ContactMargin = Margin };
            single.Connect(agency);
            var random = new Random(seed);
            float Range(float from, float to) => from + (float)random.NextDouble() * (to - from);
            Vector2 Point(float reach) => new(Range(-reach, reach), Range(-reach, reach));

            CompositePart2D Part(float reach) => random.Next(4) switch
            {
                0 => CompositePart2D.Box(new Vector2(Range(0.2f, 1f), Range(0.2f, 1f)), Point(reach),
                    Range(-180f, 180f)),
                1 => CompositePart2D.Circle(Range(0.1f, 0.5f), Point(reach)),
                2 => CompositePart2D.Capsule(new Vector2(Range(0.2f, 1f), Range(0.2f, 1f)),
                    (CapsuleDirection2D)random.Next(2), Point(reach), Range(-180f, 180f)),
                _ => Polygon(Point(reach)),
            };

            // Corners on a circle, at some of ten equal steps, always go around a convex shape.
            CompositePart2D Polygon(Vector2 center)
            {
                var (first, radius) = (Range(0f, 36f), Range(0.2f, 0.6f));
                var steps = Enumerable.Range(0, 10).OrderBy(_ => random.Next()).Take(random.Next(3, 9)).OrderBy(x => x);
                return CompositePart2D.Polygon(steps.Select(step =>
                {
                    var angle = (first + step * 36f) * MathF.PI / 180f;
                    return center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
                }).ToArray());
            }

            for (var round = 0; round < 60; round++)
            {
                var obstacles = Enumerable.Range(0, random.Next(1, 8)).Select(_ => Part(3f)).ToArray();
                var place = new Transform2D(Point(1f), Range(-180f, 180f));
                using var obstacle = _space.CreateCompositeCollider("obstacle", obstacles, place);
                var separate = obstacles.Select(part =>
                    single.CreateCompositeCollider("obstacle", new[] { part }, place)).ToArray();

                for (var turn = 0; turn < 12; turn++)
                {
                    var parts = Enumerable.Range(0, random.Next(1, 5)).Select(_ => Part(0.7f)).ToArray();
                    var pose = new Transform2D(Point(5f), Range(-180f, 180f));
                    using var mover = _space.CreateCompositeCollider("a", parts, pose);
                    using var body = single.CreateBody("a", BodyType2D.Kinematic, pose);
                    var pieces = parts.Select(part => body.CreateCompositeCollider(new[] { part })).ToArray();
                    var label = $"{seed} {round} {turn}";
                    _space.Refresh();
                    single.Refresh();
                    Assert.That(_space.OverlapPoint(pose.Position).Contains(obstacle),
                        Is.EqualTo(single.OverlapPoint(pose.Position).Any(separate.Contains)), label);
                    var distance = Range(0f, 0.3f);
                    bool Near(float reach) => _space.OverlapCollider(mover, reach).Any();
                    Assert.That(Near(distance),
                        Is.EqualTo(pieces.Any(piece => single.OverlapCollider(piece, distance).Any())), label);
                    var ray = Vector2.Normalize(Point(1f));
                    var found = _space.RaycastAll(pose.Position, ray).Where(hit => hit.Collider == obstacle).ToArray();
                    var expected = single.RaycastAll(pose.Position, ray).Where(hit => separate.Contains(hit.Collider))
                        .ToArray();
                    Assert.That(found.Any(), Is.EqualTo(expected.Any()), label);
                    if (found.Any())
                        Assert.That(found.Single().Distance, Is.EqualTo(expected[0].Distance).Within(2e-3f), label);
                    if (Near(0.01f)) continue;

                    var move = Point(6f);
                    var moved = mover.CastMove(move);
                    var expectedMove = body.CastMove(move);
                    Assert.That(moved.Fraction * move.Length(),
                        Is.EqualTo(expectedMove.Fraction * move.Length()).Within(Margin), label + " move");
                    var degrees = Range(-360f, 360f);
                    var turned = mover.CastRotate(degrees);
                    var expectedTurn = body.CastRotate(degrees);
                    Assert.That(turned.Fraction * MathF.Abs(degrees),
                        Is.EqualTo(expectedTurn.Fraction * MathF.Abs(degrees)).Within(1f), label + " turn");
                }

                foreach (var piece in separate) piece.Dispose();
            }
        }

        // Without friction, a landing changes only the speed downward.
        [Test]
        public void FastBodiesLandOnSeamsWithoutFallingThroughOrCatching([Range(0, 5)] int seed)
        {
            const int Count = 120;
            var random = new Random(seed);
            float Range(float from, float to) => from + (float)random.NextDouble() * (to - from);

            var overlap = seed % 2 * 0.1f;
            _space.CreateCompositeCollider("floor", Enumerable.Range(-20, Count * 4 + 40)
                .Select(index => Box(0.5f + overlap, 0.5f, index * 0.5f, -0.25f))).Friction = 0f;
            var bodies = Enumerable.Range(0, Count).Select(index =>
            {
                var (kind, size, turns) = (random.Next(4), Range(0.03f, 0.25f), seed > 3);
                // Above a seam, give or take.
                var body = _space.CreateBody("body", BodyType2D.Dynamic, Pose(index * 2f + 0.25f + Range(-0.1f, 0.1f),
                    Range(0.5f, 1.5f), turns ? Range(0f, 360f) : 0f));
                body.FreezeRotation = !turns;
                ColliderHandle2D collider = kind switch
                {
                    0 => body.CreateBoxCollider(new Vector2(size * 2f), null, 2U, 1U),
                    1 => body.CreateCircleCollider(size, null, 2U, 1U),
                    2 => body.CreateCapsuleCollider(new Vector2(size, size * 2f), layers: 2U, masks: 1U),
                    _ => body.CreateCompositeCollider(new[]
                    {
                        Box(size, size * 2f, size * -0.5f), Box(size, size * 2f, size * 0.5f),
                    }, null, 2U, 1U),
                };
                collider.Friction = 0f;
                var speed = Range(1f, 2f) * (random.Next(2) * 2 - 1);
                body.LinearVelocity = new Vector2(speed, -Range(1f, size * 70f));
                return (Body: body, Speed: speed, Size: size, Kind: kind);
            }).ToArray();

            for (var step = 0; step < 90; step++) _space.Update(1f / 60f);
            foreach (var (body, speed, size, kind) in bodies)
            {
                var label = $"kind {kind} size {size} speed {speed}: {body.Position} {body.LinearVelocity}";
                Assert.That(body.Position.Y, Is.GreaterThan(size * 0.4f), label);
                if (seed > 3) continue;
                Assert.That(body.Position.Y, Is.EqualTo(size).Within(0.003f), label);
                Assert.That(body.LinearVelocity.X, Is.EqualTo(speed).Within(0.02f), label);
            }
        }

        // A row of cells in the same place as the parts, for bodies made of parts.
        [TestCase("boxes", 3f)]
        [TestCase("boxes", 8f)]
        [TestCase("person", 3f)]
        [TestCase("person", 8f)]
        public void CompositeBodiesSlideOverTileTerrain(string shape, float speed)
        {
            _space.CreateTileCollider("ground", new Vector2(0.5f),
                Enumerable.Range(-20, 80).Select(x => new Vector2Int(x, -1))).Friction = 0f;
            var body = Faller(shape, 0f, 0.6f);
            Run(0.5f);
            body.LinearVelocity = new Vector2(speed, 0f);
            for (var index = 1; index <= 240; index++)
            {
                _space.Update(Step);
                Assert.That(body.LinearVelocity.X, Is.EqualTo(speed).Within(speed * 1e-3f), $"{index}");
                Assert.That(body.Position.Y, Is.EqualTo(0.5f).Within(0.003f), $"{index}");
            }
        }

        // Ramps of many polygons, up and down again, with sides that other polygons cover.
        [Test]
        public void BodiesFollowSlopesOfPolygons([Values("box", "circle", "capsule", "boxes")] string shape)
        {
            static float Height(float x) => x < 0f ? 0f : MathF.Min(x, 20f - x) * 0.25f;
            _space.Gravity = new Vector2(0f, -30f);
            var hill = _space.CreateCompositeCollider("hill", Enumerable.Range(-4, 24).Select(x =>
                CompositePart2D.Polygon(new Vector2(x, -1f), new Vector2(x + 1f, -1f),
                    new Vector2(x + 1f, Height(x + 1f)), new Vector2(x, Height(x)))));
            hill.Friction = 0f;
            var body = Faller(shape, 1f, 1.5f);
            Run(0.25f);
            var energy = float.NaN;
            body.LinearVelocity = new Vector2(12f, 3f);
            for (var index = 0; index < 60; index++)
            {
                _space.Update(Step);
                var now = body.LinearVelocity.LengthSquared() * 0.5f + body.Position.Y * 30f;
                if (index > 5 && body.Position.X < 9f)
                {
                    Assert.That(MathF.Atan2(body.LinearVelocity.Y, body.LinearVelocity.X),
                        Is.EqualTo(MathF.Atan(0.25f)).Within(0.01f), $"{index} {body.Position} {body.LinearVelocity}");
                    Assert.That(now, Is.EqualTo(energy).Within(0.5f), $"{index}");
                }

                if (float.IsNaN(energy) || index <= 5) energy = now;
            }
            Assert.That(body.Position.X, Is.GreaterThan(5f));
        }

        [Test]
        public void OverhangingPartsTipTheBody()
        {
            Ground().Friction = 1f;
            var ell = _space.CreateBody("ell", BodyType2D.Dynamic, Pose(-3f, 0.001f));
            // The upper box hangs far over the edge of the lower one.
            ell.CreateCompositeCollider(new[] { Box(1f, 0.5f, 0f, 0.25f), Box(4f, 0.5f, 1.8f, 0.75f) });
            var stable = _space.CreateBody("stable", BodyType2D.Dynamic, Pose(6f, 0.001f));
            stable.CreateCompositeCollider(new[] { Box(1f, 0.5f, 0f, 0.25f), Box(1.6f, 0.5f, 0.2f, 0.75f) });
            Run(2f);
            Assert.That(ell.Pose.Rotation, Is.LessThan(-8f));
            Assert.That(stable.Pose.Rotation, Is.EqualTo(0f).Within(0.1f));
            Assert.That(stable.Position.Y, Is.EqualTo(0f).Within(0.003f));
        }

        [Test]
        public void ACompositeWeighsLikeItsPartsOnOneBody()
        {
            var parts = new[]
            {
                Box(1f, 0.4f, 0.5f, 0.1f, 30f), Box(0.3f, 0.9f, -0.6f, 0.4f), Box(0.5f, 0.5f, 0f, -0.7f, 10f),
            };
            _space.Gravity = Vector2.Zero;
            _space.CreateCircleCollider("post", 0.2f, Pose(3f, 0.6f));
            Transform2D Fly(Action<RigidbodyHandle2D> add)
            {
                var body = _space.CreateBody("body", BodyType2D.Dynamic, Pose(0f));
                add(body);
                body.Mass = 3f;
                body.LinearVelocity = new Vector2(6f, 0f);
                body.AngularVelocity = -40f;
                Run(1f);
                var pose = body.Pose;
                body.Dispose();
                return pose;
            }

            var together = Fly(body => body.CreateCompositeCollider(parts));
            var apart = Fly(body =>
            {
                foreach (var part in parts) body.CreateCompositeCollider(new[] { part });
            });
            // It turns around the common center and bounces off the post to the same side.
            Assert.That(MathF.Abs(together.Rotation + 40f), Is.GreaterThan(20f));
            Assert.That(together.Rotation, Is.EqualTo(apart.Rotation).Within(0.5f));
            Assert.That(Vector2.Distance(together.Position, apart.Position), Is.LessThan(0.01f));
        }

        [Test]
        public void PartsCoverTheirShapes()
        {
            var parts = new[]
            {
                Box(2f, 1f, 5f, 0f, 90f), CompositePart2D.Circle(0.5f, new Vector2(0f, 5f)),
                CompositePart2D.Capsule(new Vector2(1f, 3f), offset: new Vector2(-5f, 0f), rotation: 90f),
                CompositePart2D.Capsule(new Vector2(3f, 1f), CapsuleDirection2D.Horizontal, new Vector2(0f, -5f)),
                CompositePart2D.Polygon(Vector2.Zero, new Vector2(0f, 1f), new Vector2(2f, 0f)),
            };
            var shape = _space.CreateCompositeCollider("shape", parts, Pose(10f, 20f, 90f));
            Assert.That(shape.Parts, Is.EqualTo(parts));
            _space.Refresh();
            // Local points, turned by a quarter around the pose.
            bool Filled(float x, float y) => _space.OverlapPoint(new Vector2(10f - y, 20f + x)).Contains(shape);
            foreach (var (x, y) in new[]
            {
                (5.49f, 0.99f), (4.51f, -0.99f), (0.34f, 5.34f), (-6.49f, 0f), (-5.9f, 0.45f), (1.49f, -5f),
                (0.9f, -4.55f), (0.02f, 0.9f), (1.8f, 0.05f),
            }) Assert.That(Filled(x, y), Is.True, $"{x} {y}");
            foreach (var (x, y) in new[]
            {
                (5.51f, 0f), (5f, 1.01f), (0.4f, 5.4f), (-6.51f, 0f), (-6.45f, 0.45f), (0f, -4.49f), (1f, 0.52f),
                (-0.01f, 0.1f), (3f, 0f), (0f, 3f),
            }) Assert.That(Filled(x, y), Is.False, $"{x} {y}");
        }

        [Test]
        public void PolygonsKeepTheirOutlineInEitherDirection()
        {
            var corners = new[] { Vector2.Zero, new Vector2(2f, 0f), new Vector2(2f, 1f), new Vector2(0f, 1f) };
            Assert.That(CompositePart2D.Polygon(corners).Corners, Is.EqualTo(corners));
            Assert.That(CompositePart2D.Polygon(corners.Reverse().ToArray()).Corners, Is.EquivalentTo(corners));
            // Corners on a straight side, repeated ones and corners too flat to matter are left out.
            Assert.That(CompositePart2D.Polygon(Vector2.Zero, new Vector2(1f, -0.005f), new Vector2(2f, 0f),
                new Vector2(2f, 0.5f), new Vector2(2f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f)).Corners,
                Is.EqualTo(corners));
            Assert.That(CompositePart2D.Capsule(new Vector2(1f, 0.5f)).Corners, Has.Count.EqualTo(1));

            foreach (var wrong in new[]
            {
                Array.Empty<Vector2>(),
                new[] { Vector2.Zero, Vector2.UnitX },
                new[] { Vector2.Zero, Vector2.UnitX, new Vector2(2f, 0f) },
                // A dent, a crossing and a star that goes around twice.
                new[] { Vector2.Zero, new Vector2(2f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f) },
                new[] { Vector2.Zero, new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 1f) },
                Enumerable.Range(0, 5).Select(index => new Vector2(MathF.Cos(index * 4f * MathF.PI / 5f),
                    MathF.Sin(index * 4f * MathF.PI / 5f))).ToArray(),
            }) Assert.Throws<ArgumentException>(() => CompositePart2D.Polygon(wrong));
        }

        // The engine drops corners of nearly round polygons on its own, and fails if none are left.
        [TestCase(12), TestCase(100), TestCase(1000)]
        public void ManyCornersMakeAlmostACircle(int count)
        {
            var part = CompositePart2D.Polygon(Enumerable.Range(0, count).Select(index => new Vector2(
                MathF.Cos(index * 2f * MathF.PI / count), MathF.Sin(index * 2f * MathF.PI / count))).ToArray());
            var ball = _space.CreateCompositeCollider("ball", new[] { part }, Pose(0f, 2.5f));
            Ground();
            Assert.That(ball.CastMove(new Vector2(0f, -3f)).Fraction * 3f, Is.EqualTo(1.5f).Within(0.04f));
            Assert.That(_space.OverlapCollider(ball, 1.55f), Is.Not.Empty);
            Assert.That(_space.OverlapCollider(ball, 1.45f), Is.Empty);
        }

        [Test]
        public void ACompositeIsOneColliderInQueriesAndContacts()
        {
            var ground = _space.CreateCompositeCollider("ground", Row(-10, 11), callbacks: Log("ground"));
            var box = _space.CreateBoxCollider("box", new Vector2(3f, 1f), Pose(0.1f, 0.45f), Log("box"));
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "ground.Enter", "box.Enter" }));
            Assert.That(_agency.ColliderObjects, Has.Count.EqualTo(2));
            Assert.That(_space.RaycastAll(new Vector2(-20f, -0.25f), Vector2.UnitX), Has.Count.EqualTo(1));
            Assert.That(_space.Raycast(new Vector2(4f, 3f), -Vector2.UnitY, out var hit), Is.True);
            Assert.That((hit.Collider, hit.Distance), Is.EqualTo(((ColliderHandle<Vector2>)ground, 3f)));
            Assert.That(Vector2.Distance(hit.Normal, Vector2.UnitY), Is.LessThan(1e-4f));
            Assert.That(_space.OverlapBox(Pose(0f), new Vector2(4f, 0.2f)), Is.EquivalentTo(
                new ColliderHandle2D[] { ground, box }));

            // Seven parts touch the box; no two of them report the same point, and no inner side is among them.
            var points = box.Collisions.Single().ContactPoints;
            Assert.That(points, Has.Count.EqualTo(8));
            foreach (var point in points)
            {
                Assert.That(Vector2.Distance(point.Normal, Vector2.UnitY), Is.LessThan(1e-3f));
                Assert.That(point.Separation, Is.EqualTo(-0.05f).Within(1e-3f));
                Assert.That(point.Position.Y, Is.EqualTo(-0.025f).Within(1e-3f));
            }
            Assert.That(points.Max(point => point.Position.X) - points.Min(point => point.Position.X),
                Is.EqualTo(3f).Within(0.01f));

            box.Pose = Pose(0f, 5f);
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "ground.Exit", "box.Exit" }));
        }

        [Test]
        public void WalkingByChecksCrossesTheSeamsAndStopsAtTheWall([Values] bool composite)
        {
            var ground = Ground(Box(0.5f, 0.5f, 6.25f, 0.25f), Box(0.5f, 0.5f, 6.25f, 0.75f));
            ColliderHandle2D walker = composite
                ? _space.CreateCompositeCollider("walker", new[]
                {
                    Box(0.5f, 1f, -0.25f), Box(0.5f, 1f, 0.25f),
                }, Pose(0f, 0.6f))
                : _space.CreateBoxCollider("walker", Vector2.One, Pose(0f, 0.6f));
            void Move(float x, float y)
            {
                var translation = new Vector2(x, y);
                walker.Pose = new Transform2D(walker.Pose.Position
                    + translation * walker.CastMove(translation).Fraction, 0f);
            }

            for (var index = 0; index < 150; index++)
            {
                Move(0f, -0.05f);
                Move(0.05f, 0f);
                Assert.That(walker.Pose.Position.Y, Is.EqualTo(index < 1 ? 0.55f : 0.5f).Within(1e-3f));
                Assert.That(walker.Pose.Position.X, Is.EqualTo(MathF.Min(5.5f, (index + 1) * 0.05f)).Within(1e-3f));
            }

            var result = walker.CastMove(Vector2.UnitX);
            Assert.That(result.Collider, Is.SameAs(ground));
            Assert.That(result.Point.X, Is.EqualTo(6f).Within(1e-3f));
            Assert.That(Vector2.Distance(result.Normal, -Vector2.UnitX), Is.LessThan(1e-3f));
            Assert.That(walker.CastMove(new Vector2(-1f, 0f)).IsBlocked, Is.False);
            Assert.That(walker.CastMove(new Vector2(0f, 1f)).IsBlocked, Is.False);
        }

        [Test]
        public void ChangingPartsRenewsContactsWithoutBreakingRelations()
        {
            var platform = _space.CreateCompositeCollider("platform", Row(-4, 4), callbacks: Log("platform"));
            var probe = _space.CreateBoxCollider("probe", Vector2.One, Pose(0f, 0.45f));
            _space.Refresh();
            Drain();
            foreach (var depth in new[] { 0.1f, 0.02f, 0.08f, 0.03f })
            {
                // The top moves up or down while nothing changes its place.
                platform.Parts = Row(-4, 4).Select((_, index) => Box(0.5f, 0.45f + depth, (index - 3.5f) * 0.5f,
                    (depth - 0.05f - 0.5f) * 0.5f)).ToArray();
                _space.Refresh();
                var points = probe.Collisions.Single().ContactPoints;
                Assert.That(points, Is.Not.Empty);
                foreach (var point in points)
                {
                    Assert.That(point.Separation, Is.EqualTo(-depth).Within(1e-3f));
                    Assert.That(Vector2.Distance(point.Normal, Vector2.UnitY), Is.LessThan(1e-3f));
                }
            }

            Assert.That(Drain(), Is.Empty);
            platform.Parts = new[] { Box(1f, 0.5f, -1.5f, -0.25f) };
            _space.Refresh();
            Assert.That(Drain(), Is.EqualTo(new[] { "platform.Exit" }));
        }

        [Test]
        public void ChangingPartsDropsRestingBodiesAndKeepsThePlaceOfTheOthers()
        {
            var ground = Ground();
            var faller = Faller("box", 0f, 0.5f);
            var stays = Faller("boxes", 6f, 0.5f);
            Run(4f);
            ground.Parts = Row(8, 20);
            Run(0.5f);
            Assert.That(faller.Position.Y, Is.LessThan(-0.5f));
            Assert.That(stays.Position.Y, Is.EqualTo(0.5f).Within(0.003f));

            var collider = (CompositeCollider2D)stays.Colliders.Single();
            collider.Parts = new[] { Box(1f, 2f) };
            Run(1f);
            Assert.That(stays.Position.Y, Is.EqualTo(1f).Within(0.01f));
            ground.Pose = Pose(0f, -1f, 0.01f);
            Run(1f);
            Assert.That(stays.Position.Y, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void PartsMayBeEmptyAndFilledLater([Values] bool withBody)
        {
            var body = _space.CreateBody("body", BodyType2D.Dynamic, Pose(0f, 2f));
            var collider = withBody
                ? body.CreateCompositeCollider(Array.Empty<CompositePart2D>())
                : _space.CreateCompositeCollider("alone", Array.Empty<CompositePart2D>(), Pose(0f, 2f));
            Ground();
            collider.Friction = 0f;
            _space.Refresh();
            Assert.That(_space.OverlapPoint(new Vector2(0f, 2f)), Is.Empty);
            Assert.That(_space.OverlapCollider(collider, 5f), Is.Empty);
            Assert.That(collider.CastMove(new Vector2(0f, -5f)).IsBlocked, Is.False);
            Assert.That(collider.CastRotate(90f).IsBlocked, Is.False);
            collider.Parts = new[] { Box(0.5f, 1f, -0.25f), Box(0.5f, 1f, 0.25f) };
            _space.Refresh();
            Assert.That(_space.OverlapPoint(new Vector2(0.4f, 2.4f)), Is.EqualTo(new[] { collider }));
            Assert.That(collider.CastMove(new Vector2(0f, -5f)).Fraction * 5f, Is.EqualTo(1.5f).Within(1e-3f));
            Run(1f);
            Assert.That(body.Position.Y, withBody ? Is.EqualTo(0.5f).Within(0.003f) : Is.LessThan(-1f));
            collider.Parts = Array.Empty<CompositePart2D>();
            Run(0.5f);
            Assert.That(_space.OverlapPoint(collider.Pose.Position), Is.Empty);
            if (withBody) Assert.That(body.Position.Y, Is.LessThan(-0.5f));
        }

        // The engine stops fast bodies by the thickness of the thinnest part.
        [Test]
        public void FastBodiesDoNotPassThinParts([Values] bool compositeBody)
        {
            _space.Gravity = Vector2.Zero;
            var wall = _space.CreateCompositeCollider("wall", Enumerable.Range(-5, 11)
                .Select(y => Box(0.02f, 1f, 5f, y)));
            wall.Friction = 0f;
            var bullets = new List<RigidbodyHandle2D>();
            for (var index = 0; index < 20; index++)
            {
                var body = _space.CreateBody("bullet", BodyType2D.Dynamic, Pose(0f, -4f + index * 0.4f));
                bullets.Add(body);
                body.ContinuousDetection = true;
                if (compositeBody) body.CreateCompositeCollider(new[] { Box(0.05f, 0.1f), Box(0.05f, 0.1f, 0.05f) });
                else body.CreateCircleCollider(0.05f);
                body.LinearVelocity = new Vector2(100f + index * 7f, 0f);
            }

            Run(0.25f);
            foreach (var bullet in bullets) Assert.That(bullet.Position.X, Is.LessThan(5f));
        }

        [Test]
        public void FiltersTriggersAndDisposalWorkAsForOtherColliders()
        {
            var ground = _space.CreateCompositeCollider("ground", Row(-10, 10), null, Log("ground"), 2U, 4U);
            var box = _space.CreateBoxCollider("box", Vector2.One, Pose(0f, 1f), null, 4U, 2U);
            var other = _space.CreateCompositeCollider("other", new[] { Box(1f, 1f) }, Pose(3f, 1f));
            Assert.That(box.CastMove(new Vector2(0f, -5f)).Collider, Is.SameAs(ground));
            Assert.That(other.CastMove(new Vector2(0f, -5f)).IsBlocked, Is.False);
            Assert.That(ground.Friction, Is.EqualTo(0.5f));
            Assert.That(ground.AttachedRigidbody, Is.Null);
            ground.IsTrigger = true;
            _space.Refresh();
            Assert.That(box.CastMove(new Vector2(0f, -5f)).IsBlocked, Is.False);
            box.Pose = Pose(0f, 0.2f);
            _space.Refresh();
            Assert.That(Drain(), Is.Empty);
            Assert.That(_space.OverlapCollider(box), Is.EqualTo(new[] { ground }));
            ground.IsTrigger = false;
            ground.Enabled = false;
            _space.Refresh();
            Assert.That(box.CastMove(new Vector2(0f, -5f)).IsBlocked, Is.False);
            ground.Dispose();
            Assert.That(_agency.ColliderObjects, Has.Count.EqualTo(2));
            Assert.Throws<ObjectDisposedException>(() => ground.Parts = Array.Empty<CompositePart2D>());
        }

        [Test]
        public void InvalidValuesAreRejected()
        {
            var ground = Ground();
            var before = ground.Parts;
            var missing = new CompositePart2D[] { null };
            Assert.Throws<ArgumentNullException>(() => _space.CreateCompositeCollider("a", null));
            Assert.Throws<ArgumentNullException>(() => _space.CreateCompositeCollider(null, before));
            Assert.Throws<ArgumentException>(() => _space.CreateCompositeCollider("a", missing));
            Assert.Throws<ArgumentNullException>(() => ground.Parts = null);
            Assert.Throws<ArgumentException>(() => ground.Parts = missing);
            Assert.That(ground.Parts, Is.EqualTo(before));
            Assert.That(_agency.ColliderObjects, Has.Count.EqualTo(1));

            foreach (var wrong in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => CompositePart2D.Box(new Vector2(wrong, 1f)));
                Assert.Throws<ArgumentOutOfRangeException>(() => CompositePart2D.Box(new Vector2(1f, wrong)));
                Assert.Throws<ArgumentOutOfRangeException>(() => CompositePart2D.Circle(wrong));
                Assert.Throws<ArgumentOutOfRangeException>(() => CompositePart2D.Capsule(new Vector2(wrong, 1f)));
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => Box(1f, 1f, 0f, 0f, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => CompositePart2D.Circle(1f, new Vector2(float.NaN, 0f)));
            Assert.Throws<ArgumentNullException>(() => CompositePart2D.Polygon(null));
        }

        [Test]
        public void CompositesMadeBeforeTheConnectionAppearWithIt()
        {
            using var agency = new PhysicalAgency2DRapier();
            using var space = new PhysicalSpace2D();
            var parts = Row(0, 4);
            var ground = space.CreateCompositeCollider("ground", parts, Pose(0f, 1f));
            var body = space.CreateBody("body", BodyType2D.Dynamic, Pose(1f, 2f));
            var onBody = body.CreateCompositeCollider(parts);
            onBody.Parts = new[] { Box(1f, 1f) };
            ground.Parts = Row(0, 2);
            Assert.That((ground.Parts.Count, onBody.Parts.Count), Is.EqualTo((2, 1)));
            Assert.That(onBody.AttachedRigidbody, Is.SameAs(body));
            space.Connect(agency);
            space.Refresh();
            Assert.That(space.OverlapPoint(new Vector2(0.9f, 0.75f)), Is.EqualTo(new[] { ground }));
            Assert.That(space.OverlapPoint(new Vector2(1.1f, 0.75f)), Is.Empty);
            Assert.That(space.OverlapPoint(new Vector2(1.4f, 2.4f)), Is.EqualTo(new[] { onBody }));
        }
    }

    [TestFixture, Category("SpatialSystem")]
    public class SpatialCompositeSupport2DTests
    {
        [Test]
        public void EnginesWithoutCompositesRefuseThem()
        {
            using var fixture = new SpatialFixture2D();
            var before = fixture.Agency.ColliderObjects.Count;
            Assert.Throws<NotSupportedException>(() =>
                fixture.Space.CreateCompositeCollider("a", new[] { CompositePart2D.Circle(1f) }));
            Assert.That(fixture.Agency.ColliderObjects, Has.Count.EqualTo(before));
            fixture.Space.Update(0.02f);
        }
    }
}
