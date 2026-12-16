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
    public class SpatialRapier3DTests
    {
        private const float Tolerance = 1e-4f;
        private CollisionAgency3DRapier _agency;
        private CollisionSpace3D _space;
        private readonly List<(string Name, CollisionInfo<Vector3> Info)> _log = new();


        [SetUp]
        public void SetUp()
        {
            _agency = new CollisionAgency3DRapier();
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

        private static Transform3D Pose(float x, float y = 0f, float z = 0f, Quaternion? rotation = null) =>
            new(new Vector3(x, y, z), rotation ?? Quaternion.Identity);

        private ColliderCallbacks<Vector3> Log(string name) => new(
            info => _log.Add((name + ".CollisionEnter", info)),
            info => _log.Add((name + ".CollisionStay", info)),
            info => _log.Add((name + ".CollisionExit", info)),
            info => _log.Add((name + ".TriggerEnter", info)),
            info => _log.Add((name + ".TriggerStay", info)),
            info => _log.Add((name + ".TriggerExit", info)));

        private BoxCollider3D Box(string name, float x, uint layers = 1U) =>
            _space.CreateBoxCollider(name, Vector3.One, Pose(x), Log(name), layers);

        private string[] Drain()
        {
            var names = _log.Select(entry => entry.Name).ToArray();
            _log.Clear();
            return names;
        }

        private CollisionInfo<Vector3> Logged(string name) => _log.Single(entry => entry.Name == name).Info;

        [Test]
        public void PhysicalBoundsContactEachFaceWithoutAppearingInQueries()
        {
            var bounds = new SpatialBounds<Vector3>(new Vector3(3, 4, 5), new Vector3(7, 10, 13));
            var enters = 0;
            _space.SetBounds(bounds, SpatialBoundsMode.Physical);
            _space.Update(0.02f);
            Assert.That(_space.OverlapSphere(bounds.Center, 20f), Is.Empty);
            Assert.That(_space.RaycastAll(bounds.Center, Vector3.UnitX), Is.Empty);

            var probe = _space.CreateSphereCollider("probe", 0.5f, layers: 8U, masks: 16U,
                callbacks: new ColliderCallbacks<Vector3>(collisionEnter: _ => enters++));
            foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            {
                foreach (var sign in new[] { -1f, 1f })
                {
                    var direction = axis * sign;
                    var point = bounds.Center + direction * (bounds.Size * 0.5f - Vector3.One * 0.25f);
                    probe.Pose = new Transform3D(point, Quaternion.Identity);
                    _space.Update(0.02f);
                    var contact = probe.Collisions.Single();
                    Assert.That(contact.Subject, Is.SameAs(_space));
                    Assert.That(contact.Contacts.Count, Is.EqualTo(1));
                    Assert.That(Vector3.Dot(contact.ContactPoints[0].Normal, direction), Is.LessThan(-0.99f));
                    Assert.That(_space.OverlapSphere(point, 1f), Is.EqualTo(new[] { probe }));
                }
            }

            Assert.That(enters, Is.EqualTo(6));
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

        private static Dictionary<(RapierCollider3D Other, bool Trigger), long> Relations(ColliderHandle3D handle) =>
            ((ColliderObject3DRapier)handle.ColliderObject).Source.Relations;

        private float Distance(Vector3 origin, Vector3 direction, SpatialQueryFilter? filter = null) =>
            _space.Raycast(origin, direction, out var hit, filter: filter) ? hit.Distance : float.NaN;

        [Test]
        public void ShapesBecomeNativeCollidersThatRaysHitAtTheirSurface()
        {
            var box = _space.CreateBoxCollider(new object(), Vector3.One * 2f, Pose(0f));
            var ball = _space.CreateSphereCollider(new object(), 1.5f, Pose(10f));
            var capsule = _space.CreateCapsuleCollider(new object(), 0.5f, 4f, CapsuleDirection3D.X, Pose(20f));
            Assert.That(box.ColliderObject, Is.TypeOf<ColliderObject3DRapier>());
            Assert.That(_space.Agency.ColliderObjects, Has.Count.EqualTo(3));
            _space.Update(0.02f);

            Assert.That(_space.Raycast(new Vector3(0f, 10f, 0f), -Vector3.UnitY, out var hit), Is.True);
            Assert.That(hit.Collider, Is.SameAs(box));
            Assert.That(hit.Distance, Is.EqualTo(9f).Within(Tolerance));
            Assert.That(Vector3.Distance(hit.Point, Vector3.UnitY), Is.LessThan(Tolerance));
            Assert.That(Vector3.Distance(hit.Normal, Vector3.UnitY), Is.LessThan(Tolerance));
            Assert.That(Distance(new Vector3(10f, 10f, 0f), -Vector3.UnitY * 3f), Is.EqualTo(8.5f).Within(Tolerance));
            Assert.That(Distance(new Vector3(30f, 0f, 0f), -Vector3.UnitX), Is.EqualTo(8f).Within(Tolerance));
            Assert.That(Distance(Vector3.Zero, Vector3.UnitY), Is.Zero);

            var hits = _space.RaycastAll(new Vector3(-10f, 0f, 0f), Vector3.UnitX);
            Assert.That(hits.Select(value => value.Collider),
                Is.EqualTo(new ColliderHandle3D[] { box, ball, capsule }));
            Assert.That(hits.Select(value => value.Distance), Is.Ordered);
            Assert.That(_space.RaycastAll(new Vector3(-10f, 0f, 0f), Vector3.UnitX, 20f), Has.Count.EqualTo(2));
        }

        [Test]
        public void AFixedRayTracksMotionAndOmitsPhysicalWalls()
        {
            _space.SetBounds(new SpatialBounds<Vector3>(new(-10), new(10)), SpatialBoundsMode.Physical);
            var box = Box("target", 4);
            var ray = new Ray<Vector3>(_space.QueryManager, "mouse", new Vector3(0, 5, 0), -Vector3.UnitY, 20);
            _space.Update(0.02f);
            _space.QueryManager.Update();
            Assert.That(ray.Hits, Is.Empty);
            box.Pose = Pose(0);
            _space.Update(0.02f);
            _space.QueryManager.Update();
            Assert.That(ray.Hits.Single().Collider, Is.SameAs(box));
            Assert.That(ray.Hits[0].Distance, Is.EqualTo(4.5f).Within(Tolerance));
            box.Pose = Pose(-4);
            _space.Update(0.02f);
            _space.QueryManager.Update();
            Assert.That(ray.Hits, Is.Empty);
        }

        [Test]
        public void PointQueriesAndPointersCoverTheShapeAndOmitPhysicalWalls()
        {
            _space.SetBounds(new SpatialBounds<Vector3>(new(-10f), new(10f)), SpatialBoundsMode.Physical);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4f);
            var first = _space.CreateBoxCollider(new object(), Vector3.One * 2f, Pose(0f));
            var turned = _space.CreateBoxCollider(
                new object(), Vector3.One * 2f, Pose(0f, rotation: turn), layers: 2U);
            var ball = _space.CreateSphereCollider(new object(), 1f, Pose(5f));
            var capsule = _space.CreateCapsuleCollider(new object(), 0.5f, 4f, pose: Pose(-5f));
            turned.IsTrigger = true;
            var mouse = new Pointer<Vector3>(_space.QueryManager, "mouse");
            _space.Update(0.02f);
            _space.QueryManager.Update();

            // The inside of a shape belongs to it, not only its surface.
            Assert.That(mouse.Hits.Select(hit => hit.Collider), Is.EqualTo(new ColliderHandle3D[] { first, turned }));
            Assert.That(mouse.Hits.All(hit => hit.Distance == 0f && hit.Normal == Vector3.Zero), Is.True);
            Assert.That(_space.OverlapPoint(new Vector3(0.9f, 0.9f, 0.9f)), Is.EqualTo(new[] { first }));
            Assert.That(_space.OverlapPoint(new Vector3(1.3f, 0f, 0f)), Is.EqualTo(new[] { turned }));
            Assert.That(_space.OverlapPoint(new Vector3(0f, 1.01f, 0f)), Is.Empty);
            Assert.That(_space.OverlapPoint(Vector3.Zero, new SpatialQueryFilter(1U)), Is.EqualTo(new[] { first }));
            Assert.That(_space.OverlapPoint(Vector3.Zero, new SpatialQueryFilter(2U, false)), Is.Empty);
            Assert.That(_space.OverlapPoint(new Vector3(5.6f, 0.6f, 0f)), Is.EqualTo(new[] { ball }));
            Assert.That(_space.OverlapPoint(new Vector3(5.8f, 0.8f, 0f)), Is.Empty);
            Assert.That(_space.OverlapPoint(new Vector3(-5f, 1.9f, 0f)), Is.EqualTo(new[] { capsule }));
            Assert.That(_space.OverlapPoint(new Vector3(-5.4f, 1.9f, 0f)), Is.Empty);

            mouse.Position = new Vector3(1.3f, 0f, 0f);
            _space.QueryManager.Update();
            Assert.That(mouse.Hits.Single().Collider, Is.SameAs(turned));
            Assert.That(mouse.Hits[0].Point, Is.EqualTo(new Vector3(1.3f, 0f, 0f)));
            turned.Pose = Pose(0f, 5f);
            _space.Update(0.02f);
            _space.QueryManager.Update();
            Assert.That(mouse.Hits, Is.Empty);
            mouse.Position = new Vector3(10.01f, 0f, 0f);
            _space.QueryManager.Update();
            Assert.That(mouse.Hits, Is.Empty);
        }

        [Test]
        public void QueriesObserveTheLastUpdate()
        {
            var box = _space.CreateBoxCollider(new object(), Vector3.One, Pose(0f));
            Assert.That(_space.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY, out _), Is.False);
            _space.Update(0.02f);
            Assert.That(_space.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY, out _), Is.True);

            // The search structure keeps the last update; a moved collider is exact again after the next one.
            box.Pose = Pose(5f);
            Assert.That(box.Pose, Is.EqualTo(Pose(5f)));
            Assert.That(_space.Raycast(new Vector3(5f, 5f, 0f), -Vector3.UnitY, out _), Is.False);
            _space.Update(0.02f);
            Assert.That(_space.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY, out _), Is.False);
            Assert.That(_space.Raycast(new Vector3(5f, 5f, 0f), -Vector3.UnitY, out _), Is.True);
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
            Assert.That(secondPoints, Has.Count.EqualTo(firstPoints.Count));
            for (var index = 0; index < firstPoints.Count; index++)
            {
                Assert.That(Vector3.Distance(firstPoints[index].Normal, -Vector3.UnitX), Is.LessThan(Tolerance));
                Assert.That(Vector3.Distance(secondPoints[index].Normal, Vector3.UnitX), Is.LessThan(Tolerance));
                Assert.That(firstPoints[index].Position.X, Is.EqualTo(0.4f).Within(Tolerance));
                Assert.That(secondPoints[index].Position, Is.EqualTo(firstPoints[index].Position));
                Assert.That(firstPoints[index].Separation, Is.EqualTo(-0.2f).Within(Tolerance));
            }
            Assert.That(Relations(first).Values.Single(), Is.EqualTo(Relations(second).Values.Single()));
            _log.Clear();

            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionStay", "B.CollisionStay" }));
            Assert.That(first.Collisions.Single().ContactPoints, Has.Count.EqualTo(firstPoints.Count));

            second.Pose = Pose(3f);
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionExit", "B.CollisionExit" }));
            Assert.That(first.Collisions, Is.Empty);
            Assert.That(Relations(first), Is.Empty);
            Assert.That(Relations(second), Is.Empty);
        }

        [Test]
        public void TriggerAndFilterChangesEndAndRestartRelations()
        {
            var first = Box("A", 0f);
            var second = Box("B", 0.8f);
            _space.Update(0.02f);
            _log.Clear();

            second.IsTrigger = true;
            _space.Update(0.02f);
            Assert.That(_log.Select(entry => entry.Name), Is.EquivalentTo(new[]
                { "A.CollisionExit", "B.CollisionExit", "A.TriggerEnter", "B.TriggerEnter" }));
            Assert.That(Logged("A.TriggerEnter").ContactPoints, Is.Empty);
            _log.Clear();

            second.Masks = 0U;
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.TriggerExit", "B.TriggerExit" }));
            _space.Update(0.02f);
            Assert.That(Drain(), Is.Empty);

            second.Masks = uint.MaxValue;
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.TriggerEnter", "B.TriggerEnter" }));

            first.Layers = 2U;
            second.Masks = 1U;
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.TriggerExit", "B.TriggerExit" }));

            first.Layers = 1U;
            second.IsTrigger = false;
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionEnter", "B.CollisionEnter" }));
            Assert.That(Relations(first).Keys.Single().Trigger, Is.False);
        }

        [Test]
        public void DisabledCollidersLeaveContactsAndQueries()
        {
            var first = Box("A", 0f);
            Box("B", 0.8f);
            _space.Update(0.02f);
            _log.Clear();

            first.Enabled = false;
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionExit", "B.CollisionExit" }));
            Assert.That(Relations(first), Is.Empty);
            Assert.That(_space.RaycastAll(new Vector3(0f, 5f, 0f), -Vector3.UnitY), Is.Empty);
            Assert.That(_space.OverlapSphere(Vector3.Zero, 0.1f), Is.Empty);

            first.Enabled = true;
            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "A.CollisionEnter", "B.CollisionEnter" }));
            Assert.That(_space.RaycastAll(new Vector3(0f, 5f, 0f), -Vector3.UnitY).Single().Collider, Is.SameAs(first));
        }

        [Test]
        public void OverlapsUseWorldShapesAndLogicalFilters()
        {
            var box = _space.CreateBoxCollider(new object(), Vector3.One, Pose(0f));
            var ball = _space.CreateSphereCollider(new object(), 0.5f, Pose(5f), layers: 2U);
            var capsule = _space.CreateCapsuleCollider(new object(), 0.5f, 2f, pose: Pose(10f), layers: 4U);
            ball.IsTrigger = true;
            _space.Update(0.02f);

            Assert.That(_space.OverlapBox(Pose(5f), Vector3.One), Is.EqualTo(new[] { ball }));
            Assert.That(_space.OverlapSphere(new Vector3(10f, 0.9f, 0f), 0.2f), Is.EqualTo(new[] { capsule }));
            Assert.That(_space.OverlapSphere(new Vector3(10.45f, 0.9f, 0f), 0.05f), Is.Empty);
            Assert.That(_space.OverlapCapsule(new Vector3(0f, -3f, 0f), new Vector3(0f, 3f, 0f), 0.1f),
                Is.EqualTo(new[] { box }));

            var all = new Vector3(30f, 4f, 4f);
            Assert.That(_space.OverlapBox(Pose(5f), all),
                Is.EquivalentTo(new ColliderHandle3D[] { box, ball, capsule }));
            Assert.That(_space.OverlapBox(Pose(5f), all, new SpatialQueryFilter(1U | 4U)),
                Is.EquivalentTo(new ColliderHandle3D[] { box, capsule }));
            Assert.That(_space.OverlapBox(Pose(5f), all, new SpatialQueryFilter(uint.MaxValue, false)),
                Is.EquivalentTo(new ColliderHandle3D[] { box, capsule }));

            var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f);
            Assert.That(_space.OverlapBox(Pose(0f, 0.8f, 0f), Vector3.One * 0.5f), Is.Empty);
            Assert.That(_space.OverlapBox(Pose(0f, 0.8f, 0f, turned), Vector3.One * 0.5f), Is.EqualTo(new[] { box }));
        }

        [Test]
        public void ShapeChangesRebuildTheNativeGeometryAroundTheCenter()
        {
            var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
            var box = _space.CreateBoxCollider(new object(), Vector3.One * 2f, Pose(0f));
            box.Size = Vector3.One * 4f;
            _space.Update(0.02f);
            Assert.That(Distance(new Vector3(0f, 10f, 0f), -Vector3.UnitY), Is.EqualTo(8f).Within(Tolerance));

            box.Size = Vector3.One * 2f;
            box.Center = Vector3.UnitY;
            box.Pose = Pose(0f, 0f, 0f, turned);
            _space.Update(0.02f);
            Assert.That(box.Center, Is.EqualTo(Vector3.UnitY));
            Assert.That(Distance(new Vector3(-1.5f, 10f, 0f), -Vector3.UnitY), Is.EqualTo(9f).Within(Tolerance));
            Assert.That(Distance(new Vector3(0.5f, 10f, 0f), -Vector3.UnitY), Is.NaN);

            var capsule = _space.CreateCapsuleCollider(new object(), 0.5f, 4f, CapsuleDirection3D.X, Pose(20f));
            _space.Update(0.02f);
            Assert.That(Distance(new Vector3(30f, 0f, 0f), -Vector3.UnitX), Is.EqualTo(8f).Within(Tolerance));
            capsule.Direction = CapsuleDirection3D.Y;
            capsule.Height = 6f;
            capsule.Radius = 1f;
            _space.Update(0.02f);
            Assert.That(Distance(new Vector3(30f, 0f, 0f), -Vector3.UnitX), Is.EqualTo(9f).Within(Tolerance));
            Assert.That(Distance(new Vector3(20f, 10f, 0f), -Vector3.UnitY), Is.EqualTo(7f).Within(Tolerance));
            capsule.Height = 1f;
            _space.Update(0.02f);
            Assert.That(Distance(new Vector3(20f, 10f, 0f), -Vector3.UnitY), Is.EqualTo(9f).Within(Tolerance));
        }

        [Test]
        public void EngineRejectsZeroSizedShapesWithoutChangingTheHandle()
        {
            Assert.Throws<SpatialEngineException>(() => _space.CreateSphereCollider(new object(), 0f));
            Assert.Throws<SpatialEngineException>(() => _space.CreateBoxCollider(new object(), Vector3.UnitX));
            Assert.That(_space.Agency.ColliderObjects, Is.Empty);

            var box = _space.CreateBoxCollider(new object(), Vector3.One, Pose(0f));
            Assert.Throws<SpatialEngineException>(() => box.Size = Vector3.Zero);
            Assert.That(box.IsValid, Is.True);
            Assert.That(box.Size, Is.EqualTo(Vector3.One));
            Assert.Throws<SpatialEngineException>(() => _space.OverlapSphere(Vector3.Zero, 0f));
            _space.Update(0.02f);
            Assert.That(Distance(new Vector3(0f, 10f, 0f), -Vector3.UnitY), Is.EqualTo(9.5f).Within(Tolerance));
        }

        [Test]
        public void ReleasedCollidersLeaveRelationsAndReusedSlotsStayDistinct()
        {
            var first = Box("A", 0f);
            var second = Box("B", 0.8f);
            _space.Update(0.02f);
            _log.Clear();

            // Release does not guarantee Exit; the stale native pair must not reach the slot's next collider.
            var released = ((ColliderObject3DRapier)first.ColliderObject).Source.Native;
            first.Dispose();
            Assert.That(Relations(second), Is.Empty);
            var third = Box("C", 1.6f);
            var reused = ((ColliderObject3DRapier)third.ColliderObject).Source.Native;
            Assert.That(reused.Index, Is.EqualTo(released.Index));
            Assert.That(reused.Generation, Is.Not.EqualTo(released.Generation));
            _log.Clear();

            _space.Update(0.02f);
            Assert.That(Drain(), Is.EquivalentTo(new[] { "B.CollisionEnter", "C.CollisionEnter" }));
            Assert.That(second.Collisions.Single().Subject, Is.EqualTo("C"));
            Assert.That(Relations(second).Keys.Single().Other,
                Is.SameAs(((ColliderObject3DRapier)third.ColliderObject).Source));

            var thirdObject = third.ColliderObject;
            _space.Dispose();
            Assert.That(_agency.IsValid, Is.True);
            Assert.That(third.IsValid, Is.False);
            Assert.That(thirdObject.IsValid, Is.False);
            Assert.That(_agency.ColliderObjects, Is.Empty);
        }
    }
}
