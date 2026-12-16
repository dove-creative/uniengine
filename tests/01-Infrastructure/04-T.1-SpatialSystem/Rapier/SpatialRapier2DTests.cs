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
    public class SpatialRapier2DTests
    {
        private const float Tolerance = 1e-4f;
        private CollisionAgency2DRapier _agency;
        private CollisionSpace2D _space;
        private readonly List<(string Name, CollisionInfo<Vector2> Info)> _log = new();


        [SetUp]
        public void SetUp()
        {
            _agency = new CollisionAgency2DRapier();
            _space = new CollisionSpace2D();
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

        private ColliderCallbacks<Vector2> Log(string name) => new(
            info => _log.Add((name + ".CollisionEnter", info)),
            info => _log.Add((name + ".CollisionStay", info)),
            info => _log.Add((name + ".CollisionExit", info)),
            info => _log.Add((name + ".TriggerEnter", info)),
            info => _log.Add((name + ".TriggerStay", info)),
            info => _log.Add((name + ".TriggerExit", info)));

        private BoxCollider2D Box(string name, float x) =>
            _space.CreateBoxCollider(name, Vector2.One, Pose(x), Log(name));

        private string[] Drain()
        {
            var names = _log.Select(entry => entry.Name).ToArray();
            _log.Clear();
            return names;
        }

        private CollisionInfo<Vector2> Logged(string name) => _log.Single(entry => entry.Name == name).Info;

        [Test]
        public void PhysicalBoundsContactEachFaceWithoutAppearingInQueries()
        {
            var bounds = new SpatialBounds<Vector2>(new Vector2(3, 4), new Vector2(7, 10));
            var enters = 0;
            _space.SetBounds(bounds, SpatialBoundsMode.Physical);
            _space.Update(0.02f);
            Assert.That(_space.OverlapCircle(bounds.Center, 20f), Is.Empty);
            Assert.That(_space.RaycastAll(bounds.Center, Vector2.UnitX), Is.Empty);

            var probe = _space.CreateCircleCollider("probe", 0.5f, layers: 8U, masks: 16U,
                callbacks: new ColliderCallbacks<Vector2>(collisionEnter: _ => enters++));
            foreach (var axis in new[] { Vector2.UnitX, Vector2.UnitY })
            {
                foreach (var sign in new[] { -1f, 1f })
                {
                    var direction = axis * sign;
                    var point = bounds.Center + direction * (bounds.Size * 0.5f - Vector2.One * 0.25f);
                    probe.Pose = new Transform2D(point, 0f);
                    _space.Update(0.02f);
                    var contact = probe.Collisions.Single();
                    Assert.That(contact.Subject, Is.SameAs(_space));
                    Assert.That(contact.Contacts.Count, Is.EqualTo(1));
                    Assert.That(Vector2.Dot(contact.ContactPoints[0].Normal, direction), Is.LessThan(-0.99f));
                    Assert.That(_space.OverlapCircle(point, 1f), Is.EqualTo(new[] { probe }));
                }
            }

            Assert.That(enters, Is.EqualTo(4));
            _space.SetBounds(bounds);
            Assert.That(probe.Collisions, Is.Empty);
            _space.Update(0.02f);
            Assert.That(_space.Agency.ColliderObjects.Count, Is.EqualTo(1));
            _space.SetBounds(bounds, SpatialBoundsMode.Physical);
            _space.Update(0.02f);
            Assert.That(probe.Collisions.Count, Is.EqualTo(1));
            _space.ClearBounds();
            Assert.That(probe.Collisions, Is.Empty);
        }

        private float Distance(Vector2 origin, Vector2 direction) =>
            _space.Raycast(origin, direction, out var hit) ? hit.Distance : float.NaN;

        [Test]
        public void ShapesFollowPoseRotationOffsetAndCapsuleDirection()
        {
            var box = _space.CreateBoxCollider(new object(), new Vector2(4f, 1f), Pose(0f, 0f, 90f));
            _space.CreateCircleCollider(new object(), 1.5f, Pose(10f));
            _space.CreateCapsuleCollider(new object(), new Vector2(1f, 4f), CapsuleDirection2D.Vertical, Pose(20f));
            _space.CreateCapsuleCollider(new object(), new Vector2(4f, 1f), CapsuleDirection2D.Horizontal, Pose(30f));
            Assert.That(box.ColliderObject, Is.TypeOf<ColliderObject2DRapier>());
            _space.Update(0.02f);

            Assert.That(_space.Raycast(new Vector2(0f, 10f), -Vector2.UnitY, out var hit), Is.True);
            Assert.That(hit.Collider, Is.SameAs(box));
            Assert.That(hit.Distance, Is.EqualTo(8f).Within(Tolerance));
            Assert.That(Vector2.Distance(hit.Point, new Vector2(0f, 2f)), Is.LessThan(Tolerance));
            Assert.That(Vector2.Distance(hit.Normal, Vector2.UnitY), Is.LessThan(Tolerance));
            Assert.That(Distance(new Vector2(10f, 10f), -Vector2.UnitY), Is.EqualTo(8.5f).Within(Tolerance));
            Assert.That(Distance(new Vector2(20f, 10f), -Vector2.UnitY), Is.EqualTo(8f).Within(Tolerance));
            Assert.That(Distance(new Vector2(40f, 0f), -Vector2.UnitX), Is.EqualTo(8f).Within(Tolerance));

            box.Offset = Vector2.UnitY;
            _space.Update(0.02f);
            Assert.That(Distance(new Vector2(-1f, 10f), -Vector2.UnitY), Is.EqualTo(8f).Within(Tolerance));
            Assert.That(Distance(new Vector2(0.75f, 10f), -Vector2.UnitY), Is.NaN);
        }

        [Test]
        public void ContactsReportEnterStayExitWithPointsTowardEachReceiver()
        {
            var first = Box("A", 0f);
            var second = Box("B", 0.8f);
            _space.Update(0.02f);
            Assert.That(_log.Select(entry => entry.Name),
                Is.EquivalentTo(new[] { "A.CollisionEnter", "B.CollisionEnter" }));

            var firstPoints = Logged("A.CollisionEnter").ContactPoints;
            var secondPoints = Logged("B.CollisionEnter").ContactPoints;
            Assert.That(firstPoints, Is.Not.Empty);
            for (var index = 0; index < firstPoints.Count; index++)
            {
                Assert.That(Vector2.Distance(firstPoints[index].Normal, -Vector2.UnitX), Is.LessThan(Tolerance));
                Assert.That(Vector2.Distance(secondPoints[index].Normal, Vector2.UnitX), Is.LessThan(Tolerance));
                Assert.That(firstPoints[index].Position.X, Is.EqualTo(0.4f).Within(Tolerance));
                Assert.That(firstPoints[index].Separation, Is.EqualTo(-0.2f).Within(Tolerance));
            }
            _log.Clear();

            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionStay", "B.CollisionStay" }));

            second.Pose = Pose(3f);
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionExit", "B.CollisionExit" }));
            Assert.That(((ColliderObject2DRapier)first.ColliderObject).Source.Relations, Is.Empty);
        }

        [Test]
        public void TriggersAndOverlapsUseTheLogicalFilter()
        {
            var first = Box("A", 0f);
            var second = Box("B", 0.8f);
            var capsule = _space.CreateCapsuleCollider(new object(), new Vector2(1f, 4f), pose: Pose(10f), layers: 2U);
            second.IsTrigger = true;
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.TriggerEnter", "B.TriggerEnter" }));

            Assert.That(_space.OverlapCircle(new Vector2(10f, 1.9f), 0.2f), Is.EqualTo(new[] { capsule }));
            Assert.That(_space.OverlapCircle(new Vector2(10.45f, 1.9f), 0.05f), Is.Empty);
            Assert.That(_space.OverlapCapsule(Pose(5f), new Vector2(12f, 1f), CapsuleDirection2D.Horizontal),
                Is.EquivalentTo(new ColliderHandle2D[] { first, second, capsule }));
            Assert.That(_space.OverlapBox(Pose(5f, 0f, 90f), new Vector2(1f, 12f), new SpatialQueryFilter(1U, false)),
                Is.EqualTo(new[] { first }));

            first.Enabled = false;
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.TriggerExit", "B.TriggerExit" }));
            Assert.That(_space.OverlapCircle(Vector2.Zero, 0.1f), Is.Empty);
        }

        [Test]
        public void PointQueriesAndPointersCoverTheShapeAndOmitPhysicalWalls()
        {
            _space.SetBounds(new SpatialBounds<Vector2>(new(-10f), new(10f)), SpatialBoundsMode.Physical);
            var first = _space.CreateBoxCollider(new object(), Vector2.One * 2f, Pose(0f));
            var turned = _space.CreateBoxCollider(new object(), Vector2.One * 2f, Pose(0f, 0f, 45f), layers: 2U);
            turned.IsTrigger = true;
            var mouse = new Pointer<Vector2>(_space.QueryManager, "mouse");
            _space.Update(0.02f);
            _space.QueryManager.Update();
            Assert.That(mouse.Hits.Select(hit => hit.Collider), Is.EqualTo(new ColliderHandle2D[] { first, turned }));
            turned.Z = -1f;
            _space.QueryManager.Update();
            Assert.That(mouse.Hits.Select(hit => hit.Collider), Is.EqualTo(new ColliderHandle2D[] { turned, first }));
            Assert.That(_space.OverlapPoint(new Vector2(0.9f, 0.9f)), Is.EqualTo(new[] { first }));
            Assert.That(_space.OverlapPoint(new Vector2(1.3f, 0f)), Is.EqualTo(new[] { turned }));
            Assert.That(_space.OverlapPoint(Vector2.Zero, new SpatialQueryFilter(1U)), Is.EqualTo(new[] { first }));
            Assert.That(_space.OverlapPoint(Vector2.Zero, new SpatialQueryFilter(2U, false)), Is.Empty);

            mouse.Position = new Vector2(1.3f, 0f);
            _space.QueryManager.Update();
            Assert.That(mouse.Hits.Single().Collider, Is.SameAs(turned));
            Assert.That(mouse.Hits[0].Point, Is.EqualTo(new Vector2(1.3f, 0f)));
            turned.Pose = Pose(5f);
            _space.Update(0.02f);
            _space.QueryManager.Update();
            Assert.That(mouse.Hits, Is.Empty);
            mouse.Position = new Vector2(10.01f, 0f);
            _space.QueryManager.Update();
            Assert.That(mouse.Hits, Is.Empty);
        }

        [Test]
        public void EngineRejectsZeroSizedShapes()
        {
            Assert.Throws<SpatialEngineException>(() => _space.CreateCircleCollider(new object(), 0f));
            var box = _space.CreateBoxCollider(new object(), Vector2.One, Pose(0f));
            Assert.Throws<SpatialEngineException>(() => box.Size = new Vector2(1f, 0f));
            Assert.That(box.Size, Is.EqualTo(Vector2.One));
            Assert.That(_space.Agency.ColliderObjects, Has.Count.EqualTo(1));
        }
    }
}
