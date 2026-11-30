#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System.Numerics;
using System;
using System.Linq;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using NUnit.Framework;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.Tests
{
    public partial class SpatialUnity2DTests
    {
        [Test]
        public void SubjectContactsCopyNativePointsWithOppositeNormals()
        {
            var enters = 0;
            var stays = 0;
            var exits = 0;
            var self = _space.CreateBoxCollider(new object(), N.Vector2.One,
                callbacks: new ColliderCallbacks<Vector2>(collisionEnter: _ => enters++,
                    collisionStay: _ => stays++, collisionExit: _ => exits++));
            var subject = new object();
            var a = _space.CreateBoxCollider(subject, N.Vector2.One, Pose(0.75f));
            var b = _space.CreateBoxCollider(subject, N.Vector2.One, Pose(-0.75f));
            _space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
            Assert.That(stays, Is.Zero);
            var snapshot = self.Collisions.Single();
            Assert.That(snapshot.Contacts.Count, Is.EqualTo(2));
            var points = snapshot.Contacts.Single(c => ReferenceEquals(c.Handle, a)).ContactPoints;
            Assert.That(points.Count, Is.GreaterThan(0));
            foreach (var point in points)
            {
                Assert.That(point.Normal.Length(), Is.EqualTo(1f).Within(0.001f));
                Assert.That(point.Normal.X, Is.LessThan(-0.9f), "Normals point from the opponent to self.");
                Assert.That(point.Separation, Is.LessThanOrEqualTo(0.02f));
                Assert.That(point.Position.X, Is.InRange(-0.5f, 1.25f));
            }
            foreach (var point in a.Collisions.Single().ContactPoints)
                Assert.That(point.Normal.X, Is.GreaterThan(0.9f));
            a.Pose = Pose(0.65f);
            _space.Update(0.02f);
            var latest = self.Collisions.Single().Contacts.Single(c => ReferenceEquals(c.Handle, a)).ContactPoints;
            Assert.That(latest[0].Separation, Is.Not.EqualTo(points[0].Separation));
            Assert.That(stays, Is.EqualTo(1));
            b.Pose = Pose(10f);
            _space.Update(0.02f);
            Assert.That(exits, Is.Zero);
            Assert.That(self.Collisions.Single().Contacts.Count, Is.EqualTo(1));
            a.Pose = Pose(12f);
            _space.Update(0.02f);
            Assert.That(exits, Is.EqualTo(1));
            Assert.That(self.Collisions, Is.Empty);
            Assert.That(snapshot.Contacts.Count, Is.EqualTo(2));
            Assert.That(snapshot.ContactPoints.Count, Is.GreaterThan(0));
        }

        [Test]
        public void OneSubjectCanExposeCollisionAndTriggerContactsTogether()
        {
            var collision = 0;
            var trigger = 0;
            var self = _space.CreateBoxCollider(new object(), N.Vector2.One, layers: 1U | 8U,
                callbacks: new ColliderCallbacks<Vector2>(collisionEnter: info => collision++,
                    triggerEnter: info => { trigger++; Assert.That(info.ContactPoints, Is.Empty); }));
            var subject = new object();
            _space.CreateBoxCollider(subject, N.Vector2.One, Pose(0.75f), layers: 2U, masks: 1U);
            var sensor = _space.CreateBoxCollider(subject, N.Vector2.One, Pose(-0.75f), layers: 4U, masks: 8U);
            sensor.IsTrigger = true;
            _space.Update(0.02f);
            Assert.That((collision, trigger), Is.EqualTo((1, 1)));
            Assert.That(self.Collisions.Single().Contacts.Count, Is.EqualTo(2));
            var view = self.Filtered(1U, uint.MaxValue);
            Assert.That(view.Collisions.Single().Contacts.Single().IsTrigger, Is.False);
            Assert.That(view.Collisions.Single().ContactPoints.Count, Is.GreaterThan(0));
        }

        [Test]
        public void MultipleBitsBlockTriggersAndSurviveReactivation()
        {
            var enters = 0;
            var exits = 0;
            var self = _space.CreateBoxCollider(new object(), N.Vector2.One, layers: 1U | 8U, masks: 2U | 4U,
                callbacks: new ColliderCallbacks<Vector2>(triggerEnter: _ => enters++, triggerExit: _ => exits++));
            self.IsTrigger = true;
            var other = _space.CreateBoxCollider(new object(), N.Vector2.One, Pose(0.5f), layers: 4U, masks: 8U);
            var firstSource = ((BoxCollider2DUnity)self).Source;
            var secondSource = ((BoxCollider2DUnity)other).Source;
            _space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
            self.Masks = 2U;
            _space.Update(0.02f);
            Assert.That(exits, Is.EqualTo(1));
            Assert.That(U.Physics2D.GetIgnoreCollision(firstSource, secondSource), Is.True);
            firstSource.gameObject.SetActive(false);
            _space.Update(0.02f);
            firstSource.gameObject.SetActive(true);
            _space.Update(0.02f);
            Assert.That(U.Physics2D.GetIgnoreCollision(firstSource, secondSource), Is.True);
            Assert.That(enters, Is.EqualTo(1));
            self.Masks |= 4U;
            _space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(2));
            Assert.That(self.Collisions.Single().ContactPoints, Is.Empty);
        }
    }

    public partial class SpatialUnityAgency2DTests
    {
        [TestCase(false), TestCase(true)]
        public void BorrowedPairsRestoreOriginalIgnoreState(bool originallyIgnored)
        {
            var scene = AddScene(true);
            var a = Box(scene);
            var b = Box(scene);
            U.Physics2D.IgnoreCollision(a, b, originallyIgnored);
            using var space = new CollisionSpace2DUnity(Agency(scene, SpatialOwnership.Borrowed));
            var self = space.BindCollider(a, new object(), SpatialOwnership.Borrowed, masks: 0U);
            space.BindCollider(b, new object(), SpatialOwnership.Borrowed);
            space.Update(0.02f);
            Assert.That(U.Physics2D.GetIgnoreCollision(a, b), Is.True);
            a.gameObject.SetActive(false);
            space.Update(0.02f);
            a.gameObject.SetActive(true);
            space.Update(0.02f);
            self.Masks = uint.MaxValue;
            space.Update(0.02f);
            Assert.That(U.Physics2D.GetIgnoreCollision(a, b), Is.EqualTo(originallyIgnored));
            self.Masks = 0U;
            space.Update(0.02f);
            self.Dispose();
            Assert.That(U.Physics2D.GetIgnoreCollision(a, b), Is.EqualTo(originallyIgnored));
            Assert.That(a && b, Is.True);
        }

        [TestCase(false), TestCase(true)]
        public void LogicalFilterControlsNativePhysicalResponse(bool allowed)
        {
            var scene = AddScene(true);
            var moving = Box(scene);
            var wall = Box(scene);
            moving.transform.position = U.Vector3.left * 2f;
            var body = moving.gameObject.AddComponent<U.Rigidbody2D>();
            body.gravityScale = 0f;
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = U.Vector3.right * 2f;
#else
            body.velocity = U.Vector3.right * 2f;
#endif
            using var space = new CollisionSpace2DUnity(
                Agency(scene, SpatialOwnership.Borrowed, SpatialSimulationMode.Manual));
            space.BindCollider(moving, new object(), SpatialOwnership.Borrowed, layers: 1U | 8U,
                masks: allowed ? 4U : 2U);
            space.BindCollider(wall, new object(), SpatialOwnership.Borrowed, layers: 4U, masks: 8U);
            for (var i = 0; i < 80; i++) space.Update(0.02f);
            if (allowed) Assert.That(body.position.x, Is.LessThan(-0.8f));
            else Assert.That(body.position.x, Is.GreaterThan(0.8f));
        }

        [Test]
        public void ExternalUpdatesRetainPointsWithoutAnotherSimulation()
        {
            var scene = AddScene(true);
            var a = Box(scene);
            var b = Box(scene);
            b.transform.position = U.Vector3.right * 0.75f;
            var body = a.gameObject.AddComponent<U.Rigidbody2D>();
            body.gravityScale = 0f;
            body.constraints = U.RigidbodyConstraints2D.FreezeAll;
            using var space = new CollisionSpace2DUnity(Agency(scene, SpatialOwnership.Borrowed));
            var stays = 0;
            var self = space.BindCollider(a, new object(), SpatialOwnership.Borrowed,
                new ColliderCallbacks<Vector2>(collisionStay: _ => stays++));
            space.BindCollider(b, new object(), SpatialOwnership.Borrowed);
            space.Update(0.02f);
            U.Physics2D.SyncTransforms();
            U.PhysicsSceneExtensions2D.GetPhysicsScene2D(scene).Simulate(0.02f);
            Assert.That(self.Collisions, Is.Empty, "Native callbacks only enqueue copied data.");
            space.Update(0.02f);
            var points = self.Collisions.Single().ContactPoints.ToArray();
            Assert.That(points, Is.Not.Empty);
            space.Update(0.02f);
            Assert.That(self.Collisions.Single().ContactPoints, Is.EqualTo(points));
            Assert.That(stays, Is.EqualTo(1));
        }
    }
}
#endif
