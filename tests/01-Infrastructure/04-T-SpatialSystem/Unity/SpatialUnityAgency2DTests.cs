#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystemUnity")]
    public partial class SpatialUnityAgency2DTests
    {
        private readonly List<CollisionAgency2DUnity> _agencies = new();
        private readonly List<Scene> _scenes = new();

        private Scene AddScene(bool local = false)
        {
            var scene = SceneManager.CreateScene("AgencyTest " + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(local ? LocalPhysicsMode.Physics2D : LocalPhysicsMode.None));
            _scenes.Add(scene);
            return scene;
        }

        private CollisionAgency2DUnity Agency(
            Scene scene, SpatialOwnership? ownership = null,
            SpatialSimulationMode mode = SpatialSimulationMode.External)
        {
            var agency = new CollisionAgency2DUnity(scene, ownership, mode);
            _agencies.Add(agency);
            return agency;
        }

        private static U.BoxCollider2D Box(Scene scene)
        {
            var host = new U.GameObject("existing collider");
            SceneManager.MoveGameObjectToScene(host, scene);
            return host.AddComponent<U.BoxCollider2D>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var agency in _agencies) agency.Dispose();
            yield return null;
            foreach (var scene in _scenes)
            {
                if (!scene.IsValid() || !scene.isLoaded) continue;
                var unload = SceneManager.UnloadSceneAsync(scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            _agencies.Clear();
            _scenes.Clear();
        }

        [UnityTest]
        public IEnumerator SharedPhysicsSceneSpansScenesAndSurvivesOneSceneUnloading()
        {
            var firstScene = AddScene();
            var secondScene = AddScene();
            var agency = Agency(firstScene);
            Assert.That(agency.Source, Is.EqualTo(U.Physics2D.defaultPhysicsScene));
            Assert.That(agency.Ownership, Is.EqualTo(SpatialOwnership.Borrowed));
            Assert.That(agency.SimulationMode, Is.EqualTo(SpatialSimulationMode.External));
            Assert.Throws<InvalidOperationException>(() => new CollisionAgency2DUnity(secondScene));
            var firstRaw = agency.CreateColliderComponent(Box(firstScene), SpatialOwnership.Borrowed);
            var secondRaw = agency.CreateColliderComponent(Box(secondScene), SpatialOwnership.Borrowed);
            using var space = new CollisionSpace2DUnity(agency);
            var first = SpatialTestEvents2D.Create(callbacks => space.BindCollider(firstRaw, new object(),
                callbacks: callbacks));
            var second = SpatialTestEvents2D.Create(callbacks => space.BindCollider(secondRaw, new object(),
                callbacks: callbacks));
            yield return new U.WaitForFixedUpdate();
            yield return null;
            Assert.That(space.OverlapCircle(N.Vector2.Zero, 2f), Is.EquivalentTo(new[] { first, second }));
            var unload = SceneManager.UnloadSceneAsync(firstScene);
            while (unload != null && !unload.isDone) yield return null;
            Assert.That(space.IsValid && agency.IsValid && second.IsValid, Is.True);
            Assert.That(first.IsDisposed, Is.True);
            space.Update(0.02f);
            Assert.That(space.OverlapCircle(N.Vector2.Zero, 2f), Is.EqualTo(new[] { second }));
        }

        [UnityTest]
        public IEnumerator BorrowedSourcePreservesBodyAndIsNotDestroyedOnDetach()
        {
            var scene = AddScene();
            var source = Box(scene);
            var body = source.gameObject.AddComponent<U.Rigidbody2D>();
            body.gravityScale = 0.5f;
            body.constraints = U.RigidbodyConstraints2D.FreezeRotation;
            source.includeLayers = 1 << 6;
            source.excludeLayers = 1 << 7;
            source.layerOverridePriority = 9;
            var agency = Agency(scene);
            using var space = new CollisionSpace2DUnity(agency);
            var collider = SpatialTestEvents2D.Create(callbacks => space.BindCollider(source, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            space.Update(0.02f);
            Assert.That(body.gravityScale, Is.EqualTo(0.5f));
            Assert.That(body.constraints, Is.EqualTo(U.RigidbodyConstraints2D.FreezeRotation));
            Assert.That(source.includeLayers.value, Is.EqualTo(1 << 6));
            Assert.That(source.excludeLayers.value, Is.EqualTo(1 << 7));
            Assert.That(source.layerOverridePriority, Is.EqualTo(9));
            Assert.Throws<InvalidOperationException>(() => SpatialTestEvents2D.Create(callbacks
                => space.BindCollider(source, new object(), callbacks: callbacks)));
            collider.Dispose();
            yield return null;
            Assert.That(source && body && source.gameObject, Is.True);
            Assert.That(source.enabled, Is.True);
            Assert.That(source.GetComponents<ColliderHandle2DUnity>(), Is.Empty);
            var rebound = SpatialTestEvents2D.Create(callbacks => space.BindCollider(source, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            Assert.That(rebound.IsValid, Is.True);
        }

        [UnityTest]
        public IEnumerator OwnedInjectedColliderRemovesOnlyItsComponent()
        {
            var scene = AddScene();
            var source = Box(scene);
            var host = source.gameObject;
            var agency = Agency(scene);
            using var space = new CollisionSpace2DUnity(agency);
            var collider = SpatialTestEvents2D.Create(callbacks => space.BindCollider(source, new object(),
                callbacks: callbacks));
            collider.Dispose();
            yield return null;
            Assert.That(source == null, Is.True);
            Assert.That(host != null, Is.True);
            Assert.That(scene.isLoaded, Is.True);
        }

        [UnityTest]
        public IEnumerator LocalPhysicsSceneUsesOwnedDefaultAndUnloadsItsOwner()
        {
            var scene = AddScene(true);
            var source = Box(scene);
            var agency = Agency(scene);
            Assert.That(agency.Ownership, Is.EqualTo(SpatialOwnership.Owned));
            var raw = agency.CreateColliderComponent(source);
            using var space = new CollisionSpace2DUnity(agency);
            var collider = SpatialTestEvents2D.Create(callbacks => space.BindCollider(raw, new object(),
                callbacks: callbacks));
            agency.Dispose();
            Assert.That(space.IsDisposed && collider.IsDisposed, Is.True);
            for (var frame = 0; frame < 100 && scene.IsValid() && scene.isLoaded; frame++) yield return null;
            Assert.That(scene.IsValid() && scene.isLoaded, Is.False);
        }

        [UnityTest]
        public IEnumerator BorrowedLocalPhysicsSceneKeepsItsOwnerAfterDisposal()
        {
            var scene = AddScene(true);
            var source = Box(scene);
            var agency = Agency(scene, SpatialOwnership.Borrowed);
            using var space = new CollisionSpace2DUnity(agency);
            SpatialTestEvents2D.Create(callbacks => space.BindCollider(source, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            space.Dispose();
            yield return null;
            Assert.That(scene.isLoaded && source, Is.True);
        }

        [UnityTest]
        public IEnumerator UnityDrivenEventsAreQueuedAndUnconnectedOpponentsAreIgnored()
        {
            var scene = AddScene();
            var sensor = Box(scene);
            sensor.isTrigger = true;
            var body = sensor.gameObject.AddComponent<U.Rigidbody2D>();
            body.gravityScale = 0f;
            var other = Box(scene);
            var unconnected = Box(scene);
            var agency = Agency(scene);
            using var space = new CollisionSpace2DUnity(agency);
            var first = SpatialTestEvents2D.Create(callbacks => space.BindCollider(sensor, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            var second = SpatialTestEvents2D.Create(callbacks => space.BindCollider(other, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            var enters = 0;
            SpatialTestEvents2D.For(first).TriggerEnter += pair => { Assert.That(pair.Other(first),
                Is.SameAs(second)); enters++; };
            space.Update(0.02f);
            yield return new U.WaitForFixedUpdate();
            yield return null;
            Assert.That(enters, Is.Zero);
            space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
            space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
            Assert.That(space.OverlapCircle(N.Vector2.Zero, 2f), Is.EquivalentTo(new[] { first, second }));
            Assert.That(unconnected, Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator ExternalUpdatePrunesUnboundHandlesWithoutAdvancingPhysics()
        {
            var scene = AddScene();
            var source = Box(scene);
            var agency = Agency(scene);
            var handle = agency.CreateColliderComponent(source, SpatialOwnership.Borrowed);
            using var space = new CollisionSpace2D(agency);
            U.Object.Destroy(source);
            yield return null;
            Assert.That(handle.IsDisposed, Is.False);
            space.Update(0.02f);
            Assert.That(handle.IsDisposed, Is.True);
            Assert.That(space.IsValid, Is.True);
        }

        [Test]
        public void DefaultPhysicsSceneRejectsOwnershipAndManualAdvancement()
        {
            Assert.Throws<ArgumentException>(() => new CollisionAgency2DUnity(
                U.Physics2D.defaultPhysicsScene, SpatialOwnership.Owned));
            Assert.Throws<NotSupportedException>(() => new CollisionAgency2DUnity(
                U.Physics2D.defaultPhysicsScene, simulationMode: SpatialSimulationMode.Manual));
        }

        [Test]
        public void ExistingLocalWorldCanBeAdvancedManuallyWithoutFreezingInjectedBodies()
        {
            var scene = AddScene(true);
            var source = Box(scene);
            var body = source.gameObject.AddComponent<U.Rigidbody2D>();
            body.gravityScale = 0f;
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = U.Vector2.right;
#else
            body.velocity = U.Vector2.right;
#endif
            var agency = Agency(scene, SpatialOwnership.Borrowed, SpatialSimulationMode.Manual);
            using var space = new CollisionSpace2DUnity(agency);
            var collider = SpatialTestEvents2D.Create(callbacks => space.BindCollider(source, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            space.Update(0.1f);
            Assert.That(((ColliderHandle2D)collider).Pose.Position.X, Is.GreaterThan(0.05f));
        }

        [Test]
        public void InitialInjectionRejectsOtherPhysicsScenesAndAmbiguousTriggers()
        {
            var scene = AddScene();
            var foreignScene = AddScene(true);
            var source = Box(scene);
            source.isTrigger = true;
            source.gameObject.AddComponent<U.BoxCollider2D>();
            var agency = Agency(scene);
            Assert.Throws<NotSupportedException>(() => agency.CreateColliderComponent(source));
            var foreign = Box(foreignScene);
            Assert.Throws<ArgumentException>(() => agency.CreateColliderComponent(foreign));
            Assert.That(source && foreign, Is.True);
        }
    }
}
#endif
