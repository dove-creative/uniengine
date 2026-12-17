using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.Simplex;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Simplex;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [Category("SpatialSystemSimplex")]
    public class SpatialSimplex3DTests
    {
        // Internal
        // The wall passes through the floor from (1, 0, 1) to (1, 0, 2), a half below it and three and a half above it.
        private static readonly Simplex3D Floor = new(Vector3.Zero, new Vector3(0f, 0f, 4f), new Vector3(4f, 0f, 0f));
        private static readonly Simplex3D Wall =
            new(new Vector3(1f, -0.5f, 1f), new Vector3(1f, 3.5f, 1f), new Vector3(1f, 3.5f, 9f));
        private static readonly Vector3 Away = new(100f, 0f, 0f);
        private readonly List<string> _log = new();
        private CollisionAgency3DSimplex _agency;
        private CollisionSpace3D _space;


        // Content --------------------
        [SetUp]
        public void SetUp()
        {
            _agency = new CollisionAgency3DSimplex();
            _space = new CollisionSpace3D();
            _space.Connect(_agency);
        }

        [TearDown]
        public void TearDown()
        {
            _space.Dispose();
            _agency.Dispose();
            _log.Clear();
        }

        // Query
        [Test]
        public void Queries_FindEveryKindOfShapeBeforeTheFirstUpdate()
        {
            var point = Bind("point", new Simplex3D(new Vector3(0f, 1f, 0f)));
            var line = Bind("line", new Simplex3D(new Vector3(-5f, 0f, 1f), new Vector3(5f, 0f, 1f)));
            var floor = Bind("floor", Floor);
            Bind("away", Move(Floor, Away));

            Assert.That(_space.OverlapSphere(Vector3.Zero, 1f), Is.EqualTo(new[] { point, line, floor }));
            Assert.That(_space.OverlapSphere(new Vector3(-3f, 0f, 0f), 1.5f), Is.EqualTo(new[] { line }));
            Assert.That(_space.OverlapCapsule(new Vector3(-4f, 1f, 0f), new Vector3(4f, 1f, 0f), 0.5f),
                Is.EqualTo(new[] { point }));
            Assert.That(_space.OverlapBox(new Transform3D(new Vector3(2f, 0f, 2f), Quaternion.Identity), Vector3.One),
                Is.EqualTo(new[] { floor }));
            Assert.That(_space.OverlapPoint(new Vector3(0.5f, 0f, 0.5f)), Is.EqualTo(new[] { floor }));
            Assert.That(_space.OverlapPoint(new Vector3(0.5f, 5e-6f, 0.5f)), Is.EqualTo(new[] { floor }));
            Assert.That(_space.OverlapPoint(new Vector3(0.5f, 0.1f, 0.5f)), Is.Empty);
        }

        [Test]
        public void Raycast_HitsTrianglesOnly()
        {
            Bind("line", new Simplex3D(new Vector3(-5f, 1f, 1f), new Vector3(5f, 1f, 1f)));
            var floor = Bind("floor", Floor);
            var low = Bind("low", Move(Floor, new Vector3(0f, -2f, 0f)));

            var hits = _space.RaycastAll(new Vector3(1f, 3f, 1f), new Vector3(0f, -2f, 0f));

            Assert.That(hits.Select(hit => hit.Collider), Is.EqualTo(new[] { floor, low }));
            Assert.That(hits.Select(hit => hit.Distance), Is.EqualTo(new[] { 3f, 5f }));
            Assert.That((hits[0].Point, hits[0].Normal), Is.EqualTo((new Vector3(1f, 0f, 1f), Vector3.UnitY)));
        }

        [Test]
        public void Queries_FollowTheShapeTheLayersAndTheRelease()
        {
            var collider = _agency.CreateSimplexCollider(Floor);
            var handle = _space.BindCollider(collider, "floor", null, 2U);

            collider.Shape = Move(Floor, Away);
            Assert.That(_space.OverlapSphere(Vector3.Zero, 1f), Is.Empty);
            Assert.That(_space.OverlapSphere(Away, 1f), Is.EqualTo(new[] { handle }));
            Assert.That(_space.OverlapSphere(Away, 1f, new SpatialQueryFilter(2U)), Is.EqualTo(new[] { handle }));
            Assert.That(_space.OverlapSphere(Away, 1f, new SpatialQueryFilter(1U)), Is.Empty);

            collider.Dispose();
            Assert.That(_space.OverlapSphere(Away, 1f), Is.Empty);
            Assert.That(handle.IsConnected, Is.False);
            Assert.That(() => collider.Shape = Floor, Throws.InstanceOf<ObjectDisposedException>());
        }

        [Test]
        public void DisabledColliders_AreNotFoundAndDoNotMeet()
        {
            var floor = Bind("floor", Floor);
            var wall = Bind("wall", Wall);
            Update();

            floor.Enabled = false;
            Update();

            Assert.That(_log, Is.EqualTo(new[]
            {
                "floor Enter wall", "wall Enter floor", "floor Exit wall", "wall Exit floor",
            }));
            Assert.That(_space.OverlapSphere(Vector3.Zero, 0.5f), Is.Empty);
            Assert.That(_space.Raycast(new Vector3(0.5f, 1f, 0.5f), -Vector3.UnitY, out _), Is.False);
            Assert.That(wall.Collisions, Is.Empty);

            _log.Clear();
            floor.Enabled = true;
            Update();

            Assert.That(_log, Is.EqualTo(new[] { "floor Enter wall", "wall Enter floor" }));
            Assert.That(_space.OverlapSphere(Vector3.Zero, 0.5f), Is.EqualTo(new[] { floor }));
        }

        // Contacts
        [Test]
        public void Contact_TellsBothEndsOfTheSharedLine()
        {
            var floor = Bind("floor", Floor);
            var wall = Bind("wall", Wall);
            Assert.That(wall.Collisions, Is.Empty);

            Update();

            AssertPoints(wall, "floor", Vector3.UnitY);
            AssertPoints(floor, "wall", -Vector3.UnitY);

            // The wall leaves the floor when it moves up by a half.
            static void AssertPoints(ColliderHandle<Vector3> handle, string subject, Vector3 normal)
            {
                var info = handle.Collisions.Single();
                Assert.That(info.Subject, Is.EqualTo(subject));
                Assert.That(info.ContactPoints.Select(point => point.Position), Is.EquivalentTo(new[]
                {
                    new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, 2f),
                }));
                Assert.That(info.ContactPoints.Select(point => point.Normal), Is.All.EqualTo(normal));
                Assert.That(info.ContactPoints.Select(point => point.Separation), Is.All.EqualTo(-0.5f));
            }
        }

        [Test]
        public void Contact_EntersStaysAndExits()
        {
            var wall = _agency.CreateSimplexCollider(Wall);
            _space.BindCollider(wall, "wall", Log("wall"));
            var floor = Bind("floor", Floor, false);

            Update();
            wall.Shape = Move(Wall, new Vector3(0.5f, 0f, 0f));
            Update();
            var points = floor.Collisions.Single().ContactPoints;
            Assert.That(points.Select(point => point.Position.X), Is.All.EqualTo(1.5f));
            wall.Shape = Move(Wall, Away);
            Update();
            Update();
            wall.Shape = Wall;
            Update();

            Assert.That(_log, Is.EqualTo(new[]
            {
                "wall Enter floor", "wall Stay floor", "wall Exit floor", "wall Enter floor",
            }));
        }

        [Test]
        public void Contact_IsOnlyBetweenTrianglesThatPassThroughEachOther()
        {
            Bind("floor", Floor);
            Bind("same", Floor);
            Bind("neighbor", new Simplex3D(Floor.A, Floor.B, new Vector3(0f, 2f, 0f)));
            Bind("line", new Simplex3D(new Vector3(1f, -1f, 1f), new Vector3(1f, 1f, 1f)));
            Bind("point", new Simplex3D(new Vector3(1f, 0f, 1f)));

            Update();

            Assert.That(_log, Is.Empty);
        }

        [Test]
        public void Contact_FollowsLayersAndMasks()
        {
            var floor = Bind("floor", Floor);
            var wall = Bind("wall", Wall);
            wall.Masks = 1U;
            floor.Masks = 2U;
            Update();
            Assert.That(_log, Is.Empty);

            floor.Masks = 1U;
            Update();
            floor.Layers = 2U;
            Update();

            Assert.That(_log, Is.EqualTo(new[]
            {
                "floor Enter wall", "wall Enter floor", "floor Exit wall", "wall Exit floor",
            }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Trigger_HasNoPoints(bool isFloor)
        {
            var floor = Bind("floor", Floor);
            var wall = Bind("wall", Wall, false);
            Update();

            (isFloor ? floor : wall).IsTrigger = true;
            Update();

            Assert.That(_log, Is.EqualTo(new[]
            {
                "floor Enter wall", "floor Exit wall", "floor TriggerEnter wall",
            }));
            Assert.That(wall.Collisions.Single().ContactPoints, Is.Empty);
        }

        [Test]
        public void ReleasedCollider_EndsItsContactSilently()
        {
            var wall = _agency.CreateSimplexCollider(Wall);
            var handle = _space.BindCollider(wall, "wall", Log("wall"));
            var floor = Bind("floor", Floor, false);
            Update();
            _log.Clear();

            handle.Dispose();
            wall.Dispose();
            Assert.That(floor.Collisions, Is.Empty);
            Update();

            Assert.That(_log, Is.Empty);
            Assert.That(_agency.ColliderObjects, Has.Count.EqualTo(1));
        }

        [Test]
        public void ReleasedCollider_IsLetGo()
        {
            var collider = CreateAndRelease();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.That(collider.IsAlive, Is.False);

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference CreateAndRelease()
            {
                var created = _agency.CreateSimplexCollider(Floor);
                created.Dispose();
                return new WeakReference(created);
            }
        }

        // Limits
        [Test]
        public void Pose_CanOnlyBeRead()
        {
            var handle = (ColliderHandle3D)Bind("wall", Wall);
            var pose = new Transform3D(Wall.A, Quaternion.Identity);
            Assert.That(handle.Pose, Is.EqualTo(pose));

            Assert.That(() => handle.Pose = Transform3D.Identity, Throws.InstanceOf<SpatialEngineException>());

            Assert.That(handle.IsConnected, Is.True);
            Assert.That(handle.Pose, Is.EqualTo(pose));
        }

        [Test]
        public void OtherShapes_AreRejected()
        {
            Assert.That(() => _space.CreateBoxCollider("box", Vector3.One), Throws.InstanceOf<NotSupportedException>());
            Assert.That(() => _space.CreateSphereCollider("sphere", 1f), Throws.InstanceOf<NotSupportedException>());
            Assert.That(() => _space.CreateCapsuleCollider("capsule", 1f, 2f),
                Throws.InstanceOf<NotSupportedException>());
            Assert.That(() => _space.SetBounds(new SpatialBounds<Vector3>(-Vector3.One, Vector3.One),
                SpatialBoundsMode.Physical), Throws.InstanceOf<NotSupportedException>());

            Bind("floor", Floor);
            Update();
            Assert.That(_space.OverlapSphere(Vector3.Zero, 1f), Has.Count.EqualTo(1));
        }

        [Test]
        public void DisposedAgency_LeavesTheSpaceWithoutColliders()
        {
            var floor = Bind("floor", Floor);

            _agency.Dispose();

            Assert.That((_space.IsConnected, floor.IsValid, floor.IsConnected), Is.EqualTo((false, true, false)));
            Assert.That(_space.OverlapSphere(Vector3.Zero, 1f), Is.Empty);
            Assert.That(() => _agency.CreateSimplexCollider(Floor), Throws.InstanceOf<ObjectDisposedException>());
        }

        [Test]
        public void Agencies_DoNotSeeEachOther()
        {
            using var agency = new CollisionAgency3DSimplex();
            using var space = new CollisionSpace3D();
            space.Connect(agency);
            Bind("floor", Floor);
            var wall = space.BindCollider(agency.CreateSimplexCollider(Wall), "wall", Log("wall"));

            Update();
            space.Update(1f);

            Assert.That(_log, Is.Empty);
            Assert.That(space.OverlapSphere(new Vector3(1f, 0f, 1f), 0.5f), Is.EqualTo(new[] { wall }));
        }

        // Support
        private ColliderHandle<Vector3> Bind(string name, Simplex3D shape, bool isLogged = true) =>
            _space.BindCollider(_agency.CreateSimplexCollider(shape), name, isLogged ? Log(name) : null);

        private ColliderCallbacks<Vector3> Log(string name)
        {
            return new ColliderCallbacks<Vector3>(Add("Enter"), Add("Stay"), Add("Exit"),
                Add("TriggerEnter"), Add("TriggerStay"), Add("TriggerExit"));

            Action<CollisionInfo<Vector3>> Add(string phase) => info => _log.Add($"{name} {phase} {info.Subject}");
        }

        private void Update() => _space.Update(1f);

        private static Simplex3D Move(Simplex3D shape, Vector3 offset) =>
            new(shape.A + offset, shape.B + offset, shape.C + offset);
    }
}
