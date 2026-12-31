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
    public class SpatialTile2DTests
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

        // Cells of one row, from the first to the last.
        private static IEnumerable<Vector2Int> Row(int first, int last, int y = -1) =>
            Enumerable.Range(first, last - first + 1).Select(x => new Vector2Int(x, y));

        private TileCollider2D Ground(params Vector2Int[] more) =>
            _space.CreateTileCollider("ground", new Vector2(0.5f), Row(-20, 60).Concat(more));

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
                _ => body.CreateCapsuleCollider(new Vector2(0.6f, 1f)),
            };
            collider.Friction = friction;
            return body;
        }

        [Test]
        public void CellsReachFromTheirCoordinatesToTheNextOnes()
        {
            var tiles = _space.CreateTileCollider("map", new Vector2(2f, 0.5f),
                new[] { new Vector2Int(0, 0), new Vector2Int(-2, -3), new Vector2Int(0, 0) });
            Assert.That(tiles.Cells, Is.EqualTo(new[] { new Vector2Int(0, 0), new Vector2Int(-2, -3) }));
            Assert.That(tiles.CellSize, Is.EqualTo(new Vector2(2f, 0.5f)));
            Assert.That(tiles.ColliderObject, Is.TypeOf<ColliderObject2DRapier>());
            _space.Refresh();
            bool Filled(float x, float y) => _space.OverlapPoint(new Vector2(x, y)).Contains(tiles);
            foreach (var (x, y) in new[] { (0.01f, 0.01f), (1.99f, 0.49f), (-3.99f, -1.49f), (-2.01f, -1.01f) })
                Assert.That(Filled(x, y), Is.True, $"{x} {y}");
            foreach (var (x, y) in new[] { (-0.01f, 0.1f), (2.01f, 0.1f), (1f, 0.51f), (1f, -0.01f), (-1.99f, -1.2f) })
                Assert.That(Filled(x, y), Is.False, $"{x} {y}");

            tiles.Pose = Pose(10f, 0f, 90f);
            _space.Refresh();
            Assert.That(Filled(9.75f, 1.9f), Is.True);
            Assert.That(Filled(1f, 0.25f), Is.False);
        }

        [Test]
        public void TerrainIsOneColliderInQueriesAndContacts()
        {
            var ground = _space.CreateTileCollider("ground", new Vector2(0.5f), Row(-10, 10), callbacks: Log("ground"));
            var box = _space.CreateBoxCollider("box", new Vector2(3f, 1f), Pose(0f, 0.45f), Log("box"));
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "ground.Enter", "box.Enter" }));
            Assert.That(_space.RaycastAll(new Vector2(-20f, -0.25f), Vector2.UnitX), Has.Count.EqualTo(1));
            Assert.That(_space.Raycast(new Vector2(4f, 3f), -Vector2.UnitY, out var hit), Is.True);
            Assert.That((hit.Collider, hit.Distance), Is.EqualTo(((ColliderHandle<Vector2>)ground, 3f)));
            Assert.That(Vector2.Distance(hit.Normal, Vector2.UnitY), Is.LessThan(1e-4f));
            Assert.That(_space.OverlapBox(Pose(0f), new Vector2(4f, 0.2f)), Is.EquivalentTo(
                new ColliderHandle2D[] { ground, box }));

            var points = box.Collisions.Single().ContactPoints;
            Assert.That(points, Is.Not.Empty);
            foreach (var point in points)
            {
                Assert.That(Vector2.Distance(point.Normal, Vector2.UnitY), Is.LessThan(1e-3f));
                Assert.That(point.Separation, Is.EqualTo(-0.05f).Within(1e-3f));
                Assert.That(point.Position.Y, Is.EqualTo(-0.025f).Within(1e-3f));
                Assert.That(point.Position.X, Is.InRange(-1.51f, 1.51f));
            }
            Assert.That(points.Max(point => point.Position.X) - points.Min(point => point.Position.X),
                Is.EqualTo(3f).Within(0.05f));
        }

        // The same cells as single boxes in another world have to give the same answers.
        [TestCase(0), TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5)]
        public void ChecksAndQueriesAgreeWithSingleBoxes(int seed)
        {
            using var agency = new CollisionAgency2DRapier();
            using var single = new CollisionSpace2D { ContactMargin = Margin };
            single.Connect(agency);
            var random = new Random(seed);
            float Range(float from, float to) => from + (float)random.NextDouble() * (to - from);

            for (var round = 0; round < 12; round++)
            {
                var size = new Vector2(Range(0.2f, 0.8f), Range(0.2f, 0.8f));
                var terrain = Pose(Range(-1f, 1f), Range(-1f, 1f), round % 3 == 0 ? 0f : Range(-180f, 180f));
                var cells = Enumerable.Range(0, 60).Select(_ => new Vector2Int(random.Next(-8, 8), random.Next(-8, 8)))
                    .Distinct().ToArray();
                using var tiles = _space.CreateTileCollider("map", size, cells, terrain);
                var rotation = Matrix3x2.CreateRotation(terrain.Rotation * MathF.PI / 180f);
                var boxes = cells.Select(cell => single.CreateBoxCollider("map", size, new Transform2D(terrain.Position
                    + Vector2.Transform(new Vector2(cell.X + 0.5f, cell.Y + 0.5f) * size, rotation),
                    terrain.Rotation))).ToArray();

                for (var turn = 0; turn < 60; turn++)
                {
                    var pose = Pose(Range(-5f, 5f), Range(-5f, 5f), Range(-180f, 180f));
                    var kind = random.Next(4);
                    var shape = new Vector2(Range(0.05f, 0.4f), Range(0.4f, 1.5f));
                    var offset = new Vector2(Range(-0.5f, 0.5f), Range(-0.5f, 0.5f));
                    ColliderHandle2D Create(CollisionSpace2D space)
                    {
                        if (kind == 0)
                        {
                            var box = space.CreateBoxCollider("a", shape, pose);
                            box.Offset = offset;
                            return box;
                        }

                        if (kind == 1)
                        {
                            var ball = space.CreateCircleCollider("a", shape.X, pose);
                            ball.Offset = offset;
                            return ball;
                        }

                        if (kind == 2)
                            return space.CreateCompositeCollider("a", new[]
                            {
                                CompositePart2D.Box(shape, offset * 0.5f, offset.X * 90f),
                                CompositePart2D.Circle(shape.X, -offset),
                                CompositePart2D.Polygon(Vector2.Zero, new Vector2(0.5f, 0f), new Vector2(0f, shape.X)),
                            }, pose);

                        var rod = space.CreateCapsuleCollider("a", shape, pose: pose);
                        rod.Offset = offset;
                        return rod;
                    }

                    using var mover = Create(_space);
                    using var other = Create(single);
                    var label = $"{seed} {round} {turn} {kind}";
                    _space.Refresh();
                    single.Refresh();
                    Assert.That(_space.OverlapPoint(pose.Position).Contains(tiles),
                        Is.EqualTo(single.OverlapPoint(pose.Position).Any(boxes.Contains)), label);
                    var distance = Range(0f, 0.3f);
                    var near = _space.OverlapCollider(mover, distance).Any();
                    Assert.That(near, Is.EqualTo(single.OverlapCollider(other, distance).Any()), label);
                    var ray = Vector2.Normalize(new Vector2(Range(-1f, 1f), Range(-1f, 1f)));
                    var found = _space.RaycastAll(pose.Position, ray).Where(hit => hit.Collider == tiles).ToArray();
                    var expected = single.RaycastAll(pose.Position, ray).Where(hit => boxes.Contains(hit.Collider))
                        .ToArray();
                    Assert.That(found.Any(), Is.EqualTo(expected.Any()), label);
                    if (found.Any())
                        Assert.That(found[0].Distance, Is.EqualTo(expected[0].Distance).Within(2e-3f), label);
                    if (near && _space.OverlapCollider(mover, 0.01f).Any()) continue;

                    var move = new Vector2(Range(-6f, 6f), Range(-6f, 6f));
                    var moved = mover.CastMove(move);
                    var expectedMove = other.CastMove(move);
                    Assert.That(moved.Fraction * move.Length(),
                        Is.EqualTo(expectedMove.Fraction * move.Length()).Within(Margin), label);
                    var degrees = Range(-360f, 360f);
                    var turned = mover.CastRotate(degrees);
                    var expectedTurn = other.CastRotate(degrees);
                    var reach = offset.Length() + shape.Length() / 2f;
                    var arc = MathF.Abs(turned.Fraction - expectedTurn.Fraction) * MathF.Abs(degrees)
                        * MathF.PI / 180f * reach;

                    // Corners that pass within the margin may count for one and not for the other.
                    if (arc > 0.02f)
                    {
                        var later = MathF.Max(turned.Fraction, expectedTurn.Fraction);
                        var earlier = MathF.Min(turned.Fraction, expectedTurn.Fraction);
                        Assert.That(Depth(single, other, degrees * earlier, degrees * later),
                            Is.LessThan(Margin * 1.5f),
                            $"{label}: {turned.Fraction} {expectedTurn.Fraction} of {degrees}");
                        continue;
                    }

                    if (!turned.IsBlocked || !expectedTurn.IsBlocked) continue;
                    Assert.That(turned.Collider, Is.SameAs(tiles), label);
                    // A flat side may be met anywhere along itself.
                    Assert.That(MathF.Abs(Vector2.Dot(turned.Point - expectedTurn.Point, expectedTurn.Normal)),
                        Is.LessThan(0.05f), label);
                    if (Vector2.Dot(turned.Normal, expectedTurn.Normal) > 0.8f) continue;

                    // Two corners have no single normal, but it still has to face the motion.
                    var arm = turned.Point - pose.Position;
                    var motion = new Vector2(-arm.Y, arm.X) * MathF.Sign(degrees);
                    Assert.That(Vector2.Dot(motion, turned.Normal), Is.LessThan(0.02f), label);
                }

                foreach (var box in boxes) box.Dispose();
            }
        }

        // The least inset at which the shape stays clear of the first contact in the turn.
        private static float Depth(CollisionSpace2D space, ColliderHandle2D collider, float from, float to)
        {
            var step = from + MathF.Sign(to - from) * MathF.Min(MathF.Abs(to - from), 2f);
            var saved = space.ContactMargin;
            try
            {
                for (var inset = Margin; inset < 0.05f; inset += Margin * 0.25f)
                {
                    space.ContactMargin = inset;
                    if (collider.CastRotate(step).Fraction > 0.999f) return inset;
                }

                return 0.05f;
            }
            finally { space.ContactMargin = saved; }
        }

        [TestCase("box", 1f), TestCase("box", 3f), TestCase("box", 8f),
            TestCase("capsule", 1f), TestCase("capsule", 3f), TestCase("capsule", 8f),
            TestCase("circle", 1f), TestCase("circle", 3f), TestCase("circle", 8f)]
        public void SlidingBodiesNeverCatchTheSeams(string shape, float speed)
        {
            Ground().Friction = 0f;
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

        [TestCase(0.5f, 0.5f)]
        [TestCase(2f, 0.5f)]
        [TestCase(0.25f, 1f)]
        public void CirclesTouchTheCornersOfCellsOfAnyProportion(float width, float height)
        {
            var tiles = _space.CreateTileCollider("map", new Vector2(width, height), new[] { new Vector2Int(-1, -1) });
            foreach (var degrees in new[] { 0f, 20f, 53f, 80f, 90f })
            {
                var away = new Vector2(MathF.Cos(degrees * MathF.PI / 180f), MathF.Sin(degrees * MathF.PI / 180f));
                var circle = _space.CreateCircleCollider("circle", 0.4f, new Transform2D(away * 0.398f, 0f));
                _space.Refresh();
                var contact = circle.Collisions.Single().ContactPoints.Single();
                Assert.That(Vector2.Distance(contact.Normal, away), Is.LessThan(1e-3f), $"{degrees}");
                Assert.That(contact.Separation, Is.EqualTo(-0.002f).Within(1e-4f), $"{degrees}");
                Assert.That(contact.Position.Length(), Is.LessThan(0.002f), $"{degrees}");
                circle.Dispose();
            }

            Assert.That(tiles.IsConnected, Is.True);
        }

        [Test]
        public void WheelsRollOverTerrainAndDropFromItsEdge()
        {
            Ground().Friction = 0.6f;
            var wheel = Faller("circle", 6f, 0.5f, 0.6f);
            wheel.FreezeRotation = false;
            Run(0.25f);
            wheel.LinearVelocity = new Vector2(3f, 0f);
            Run(2f);
            // A disk that starts sliding keeps two thirds of its speed once it rolls.
            Assert.That(wheel.LinearVelocity.X, Is.EqualTo(2f).Within(0.02f));
            Assert.That(wheel.AngularVelocity, Is.EqualTo(-2f / 0.5f * 180f / MathF.PI).Within(5f));
            Assert.That(wheel.Position.Y, Is.EqualTo(0.5f).Within(0.005f));
            wheel.LinearVelocity = new Vector2(20f, 0f);
            Run(2.5f);
            Assert.That(wheel.Position.Y, Is.LessThan(-1f));
        }

        [Test]
        public void WalkingByChecksCrossesTheSeamsAndStopsAtTheWall()
        {
            var ground = Ground(new Vector2Int(12, 0), new Vector2Int(12, 1), new Vector2Int(12, 2));
            var walker = _space.CreateBoxCollider(new object(), Vector2.One, Pose(0f, 0.6f));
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

        [TestCase(1e6f)]
        [TestCase(1e10f)]
        [TestCase(-1e10f)]
        [TestCase(1e30f)]
        [Timeout(5000)]
        public void ChecksFarBeyondEveryCellEndUnblocked(float x)
        {
            Ground();
            var box = _space.CreateBoxCollider("box", Vector2.One, Pose(x, 0.2f));
            Assert.That(box.CastMove(new Vector2(0f, -1f)).IsBlocked, Is.False);
            Assert.That(box.CastRotate(45f).IsBlocked, Is.False);
        }

        [Test]
        public void TurnsStopAtTheCalculatedAngle()
        {
            // The bar meets the ceiling at the angle where its corner reaches 0.4 above its center.
            var ceiling = _space.CreateTileCollider("ceiling", new Vector2(0.5f), Row(-10, 10, 0), Pose(0f, 0.4f));
            var bar = _space.CreateBoxCollider(new object(), new Vector2(1.2f, 0.3f));
            foreach (var degrees in new[] { 180f, -180f, 30f, 720f })
            {
                var result = bar.CastRotate(degrees);
                Assert.That(result.Fraction * MathF.Abs(degrees), Is.EqualTo(26.262f).Within(0.03f), $"{degrees}");
                Assert.That(result.Collider, Is.SameAs(ceiling));
                Assert.That(Vector2.Distance(result.Normal, -Vector2.UnitY), Is.LessThan(0.02f));
                Assert.That(result.Point.Y, Is.EqualTo(0.4f).Within(1e-3f));
                Assert.That(result.Point.X, Is.EqualTo(MathF.Sign(degrees) * 0.472f).Within(0.02f));
            }
            Assert.That(bar.CastRotate(26f).IsBlocked, Is.False);

            // A nearer collider beside the terrain is found first, and a farther one does not hide the terrain.
            using (var near = _space.CreateCircleCollider(new object(), 0.05f, Pose(0.55f, 0.25f)))
                Assert.That(bar.CastRotate(180f).Collider, Is.SameAs(near));
            _space.CreateCircleCollider(new object(), 0.05f, Pose(-0.4f, 0.35f));
            Assert.That(bar.CastRotate(180f).Collider, Is.SameAs(ceiling));
            ceiling.IsTrigger = true;
            _space.Refresh();
            Assert.That(bar.CastRotate(180f).Collider, Is.Not.SameAs(ceiling));
        }

        [Test]
        public void ThinBarsDoNotSkipSmallCellsInATurn()
        {
            var random = new Random(0);
            for (var index = 0; index < 100; index++)
            {
                var angle = 20f + (float)random.NextDouble() * 320f;
                var radius = 0.5f + (float)random.NextDouble() * 1.4f;
                var radians = angle * MathF.PI / 180f;
                var center = new Vector2(MathF.Cos(radians), MathF.Sin(radians)) * radius;
                using var cell = _space.CreateTileCollider(new object(), new Vector2(0.02f), new[] { Vector2Int.Zero },
                    new Transform2D(center - Vector2.Transform(new Vector2(0.01f),
                        Matrix3x2.CreateRotation(radians)), angle));
                using var bar = _space.CreateBoxCollider(new object(), new Vector2(2f, 0.02f));
                bar.Offset = Vector2.UnitX;
                var gap = MathF.Asin(0.02f / radius) * 180f / MathF.PI;
                Assert.That(bar.CastRotate(360f).Fraction * 360f, Is.EqualTo(angle - gap).Within(0.4f),
                    $"{angle} {radius}");
                Assert.That(bar.CastRotate(-360f).Fraction * 360f, Is.EqualTo(360f - angle - gap).Within(0.4f));
            }
        }

        [Test]
        public void ARestingShapeTurnsAwayFromTerrainButNotIntoIt()
        {
            Ground();
            var box = _space.CreateBoxCollider(new object(), Vector2.One, Pose(0f, 0.5f));
            Assert.That(box.CastRotate(10f).Fraction, Is.LessThan(0.02f));
            var wheel = _space.CreateCircleCollider(new object(), 0.5f, Pose(5f, 0.5f));
            Assert.That(wheel.CastRotate(360f).IsBlocked, Is.False);
            var leaning = _space.CreateBoxCollider(new object(), new Vector2(2f, 0.2f), Pose(-5f, 0.1f));
            leaning.Offset = Vector2.UnitX;
            Assert.That(leaning.CastRotate(30f).IsBlocked, Is.False);
            Assert.That(leaning.CastRotate(-30f).Fraction, Is.LessThan(0.01f));
        }

        [Test]
        public void NearnessIsMeasuredFromTheCells()
        {
            var ground = Ground();
            foreach (var shape in new[] { "box", "circle", "capsule" })
            {
                ColliderHandle2D Create(float y) => shape switch
                {
                    "box" => _space.CreateBoxCollider(new object(), Vector2.One, Pose(0f, y)),
                    "circle" => _space.CreateCircleCollider(new object(), 0.5f, Pose(0f, y)),
                    _ => _space.CreateCapsuleCollider(new object(), new Vector2(0.4f, 1f), pose: Pose(0f, y)),
                };

                using (var near = Create(0.507f))
                    Assert.That(_space.OverlapCollider(near, Margin), Is.EqualTo(new[] { ground }), shape);
                using (var far = Create(0.508f)) Assert.That(_space.OverlapCollider(far, Margin), Is.Empty, shape);
            }
        }

        [Test]
        public void RemovedCellsDropRestingBodiesAndFilledOnesBlock()
        {
            var ground = Ground();
            var body = Faller("box", 0f, 0.5f);
            Run(2f);
            var source = ((ColliderObject2DRapier)body.Colliders[0].ColliderObject).Source;
            Assert.That(source.Body.IsSleeping, Is.True);
            ground.Cells = Row(-20, 60).Where(cell => cell.X < -3 || cell.X > 2).ToArray();
            Run(0.5f);
            Assert.That(body.Position.Y, Is.LessThan(-0.4f));

            body.Position = new Vector2(10f, 0.5f);
            body.LinearVelocity = new Vector2(3f, 0f);
            ground.Cells = Row(-20, 60).Append(new Vector2Int(24, 0)).ToArray();
            Assert.That(body.CastMove(new Vector2(5f, 0f)).Fraction * 5f, Is.EqualTo(1.5f).Within(1e-3f));
            Run(2f);
            Assert.That(body.Position.X, Is.EqualTo(11.5f).Within(0.01f));
        }

        [Test]
        public void ChangingTouchedCellsRenewsContactsWithoutBreakingRelations()
        {
            var ground = _space.CreateTileCollider("ground", new Vector2(0.5f), Row(-10, 10), callbacks: Log("ground"));
            var box = _space.CreateBoxCollider("box", Vector2.One, Pose(0f, 0.49f), Log("box"));
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "ground.Enter", "box.Enter" }));

            // Only the right half stays under the box, which goes on touching the same collider.
            ground.Cells = Row(0, 10).ToArray();
            _space.Refresh();
            Assert.That(Drain(), Is.Empty);
            Assert.That(box.Collisions.Single().ContactPoints.Min(point => point.Position.X), Is.GreaterThan(-0.03f));

            ground.Cells = Row(5, 10).ToArray();
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "ground.Exit", "box.Exit" }));
            Assert.That(box.Collisions, Is.Empty);
            ground.Cells = Row(-10, 10).ToArray();
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "ground.Enter", "box.Enter" }));

            // The other collider may get a new shape in the same frame.
            ground.Cells = Row(-10, -1).ToArray();
            box.Size = new Vector2(0.4f, 0.98f);
            box.Offset = new Vector2(1f, 0f);
            _space.Refresh();
            Assert.That(Drain(), Is.EquivalentTo(new[] { "ground.Exit", "box.Exit" }));
        }

        // The engine makes contacts only at the outer cells, and a shape buried among inner ones overlaps without any.
        [Test]
        public void ShapesBuriedInTerrainOverlapItWithoutContact()
        {
            var block = _space.CreateTileCollider("block", Vector2.One,
                Enumerable.Range(0, 49).Select(index => new Vector2Int(index % 7, index / 7)));
            var buried = _space.CreateBoxCollider(new object(), new Vector2(0.3f), Pose(3.5f, 3.5f));
            var edge = _space.CreateBoxCollider(new object(), new Vector2(0.3f), Pose(0.1f, 3.5f));
            _space.Refresh();
            Assert.That(buried.Collisions, Is.Empty);
            Assert.That(_space.OverlapCollider(buried), Is.EqualTo(new[] { block }));
            Assert.That(edge.Collisions.Single().Subject, Is.EqualTo("block"));
        }

        [Test]
        public void TerrainMayBeEmptyAndFilledLater()
        {
            var ground = _space.CreateTileCollider("ground", new Vector2(0.5f), Array.Empty<Vector2Int>(),
                callbacks: Log("ground"));
            var box = _space.CreateBoxCollider("box", Vector2.One, Pose(0.25f, 0.45f));
            _space.Refresh();
            Assert.That((Drain().Length, ground.Cells.Count, ground.Enabled), Is.EqualTo((0, 0, true)));
            Assert.That(_space.OverlapPoint(new Vector2(0.25f, 0.25f)), Is.EqualTo(new[] { box }));
            Assert.That(box.CastMove(new Vector2(0f, -5f)).IsBlocked, Is.False);

            ground.Cells = Row(-2, 2).ToArray();
            _space.Refresh();
            Assert.That(Drain(), Is.EqualTo(new[] { "ground.Enter" }));
            ground.Cells = Array.Empty<Vector2Int>();
            _space.Refresh();
            Assert.That(Drain(), Is.EqualTo(new[] { "ground.Exit" }));
            ground.Enabled = false;
            _space.Refresh();
            ground.Cells = Row(-2, 2).ToArray();
            _space.Refresh();
            Assert.That(Drain(), Is.Empty);
            ground.Enabled = true;
            _space.Refresh();
            Assert.That(Drain(), Is.EqualTo(new[] { "ground.Enter" }));
        }

        [Test]
        public void FiltersTriggersAndDisposalWorkAsForOtherColliders()
        {
            var ground = _space.CreateTileCollider("ground", new Vector2(0.5f), Row(-10, 10), null, null, 2U, 4U);
            var box = _space.CreateBoxCollider("box", Vector2.One, Pose(0f, 1f), null, 4U, 2U);
            var other = _space.CreateBoxCollider("other", Vector2.One, Pose(3f, 1f));
            Assert.That(box.CastMove(new Vector2(0f, -5f)).Collider, Is.SameAs(ground));
            Assert.That(other.CastMove(new Vector2(0f, -5f)).IsBlocked, Is.False);
            Assert.That(ground.Friction, Is.EqualTo(0.5f));
            Assert.That(ground.AttachedRigidbody, Is.Null);
            ground.Dispose();
            Assert.That(box.CastMove(new Vector2(0f, -5f)).IsBlocked, Is.False);
            Assert.That(_agency.ColliderObjects, Has.Count.EqualTo(2));
            Assert.Throws<ObjectDisposedException>(() => ground.Cells = Array.Empty<Vector2Int>());
        }

        [Test]
        public void TerrainItselfIsNotCheckedAndInvalidValuesAreRejected()
        {
            var ground = Ground();
            Assert.Throws<NotSupportedException>(() => ground.CastMove(Vector2.UnitX));
            Assert.Throws<NotSupportedException>(() => ground.CastRotate(10f));
            Assert.Throws<NotSupportedException>(() => _space.OverlapCollider(ground, 0.1f));
            var cells = new[] { Vector2Int.Zero };
            foreach (var size in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    _space.CreateTileCollider("a", new Vector2(size, 1f), cells));
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    _space.CreateTileCollider("a", new Vector2(1f, size), cells));
            }
            Assert.Throws<ArgumentNullException>(() => _space.CreateTileCollider("a", Vector2.One, null));
            Assert.Throws<ArgumentNullException>(() => _space.CreateTileCollider(null, Vector2.One, cells));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                _space.CreateTileCollider("a", Vector2.One, new[] { new Vector2Int(1000001, 0) }));
            var before = ground.Cells;
            Assert.Throws<ArgumentNullException>(() => ground.Cells = null);
            Assert.Throws<ArgumentOutOfRangeException>(() => ground.Cells = new[] { new Vector2Int(0, -1000001) });
            Assert.That(ground.Cells, Is.EqualTo(before));
            Assert.That(_agency.ColliderObjects, Has.Count.EqualTo(1));

            var far = _space.CreateTileCollider("far", new Vector2(0.01f), new[] { new Vector2Int(1000000, -1000000) });
            _space.Refresh();
            Assert.That(_space.OverlapPoint(new Vector2(10000.005f, -9999.995f)), Is.EqualTo(new[] { far }));
        }

        [Test]
        public void TerrainMadeBeforeTheConnectionAppearsWithIt()
        {
            using var agency = new CollisionAgency2DRapier();
            using var space = new CollisionSpace2D();
            var ground = space.CreateTileCollider("ground", new Vector2(0.5f), Row(0, 3), Pose(0f, 1f));
            ground.Cells = Row(0, 1).ToArray();
            Assert.That((ground.Cells.Count, ground.CellSize), Is.EqualTo((2, new Vector2(0.5f))));
            space.Connect(agency);
            space.Refresh();
            Assert.That(space.OverlapPoint(new Vector2(0.9f, 0.75f)), Is.EqualTo(new[] { ground }));
            Assert.That(space.OverlapPoint(new Vector2(1.1f, 0.75f)), Is.Empty);
        }
    }

    [TestFixture, Category("SpatialSystem")]
    public class SpatialTileSupport2DTests
    {
        [Test]
        public void EnginesWithoutTerrainRefuseIt()
        {
            using var fixture = new SpatialFixture2D();
            var before = fixture.Agency.ColliderObjects.Count;
            Assert.Throws<NotSupportedException>(() =>
                fixture.Space.CreateTileCollider("a", Vector2.One, new[] { Vector2Int.Zero }));
            Assert.That(fixture.Agency.ColliderObjects, Has.Count.EqualTo(before));
            fixture.Space.Update(0.02f);
        }
    }
}
