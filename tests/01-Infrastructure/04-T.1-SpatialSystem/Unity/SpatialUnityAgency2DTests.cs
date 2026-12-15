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
            var agency = CollisionAgency2DUnity.Create(scene, ownership, mode);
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
            Assert.Throws<InvalidOperationException>(() => CollisionAgency2DUnity.Create(secondScene));
            var firstObject = agency.CreateColliderObject(Box(firstScene), SpatialOwnership.Borrowed);
            var secondObject = agency.CreateColliderObject(Box(secondScene), SpatialOwnership.Borrowed);
            using var space = SpatialUnityWorlds.Connect(agency);
            var first = SpatialTestEvents2D.Create(callbacks => space.BindCollider(firstObject, new object(),
                callbacks: callbacks));
            var second = SpatialTestEvents2D.Create(callbacks => space.BindCollider(secondObject, new object(),
                callbacks: callbacks));
            yield return new U.WaitForFixedUpdate();
            yield return null;
            Assert.That(space.OverlapCircle(N.Vector2.Zero, 2f), Is.EquivalentTo(new[] { first, second }));
            var unload = SceneManager.UnloadSceneAsync(firstScene);
            while (unload != null && !unload.isDone) yield return null;
            Assert.That(space.IsConnected && agency.IsValid && second.IsConnected, Is.True);
            Assert.That(first.IsValid && !first.IsConnected, Is.True);
            Assert.That(firstObject.IsValid, Is.False);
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
            using var space = SpatialUnityWorlds.Connect(agency);
            var colliderObject = agency.CreateColliderObject(source, SpatialOwnership.Borrowed);
            var collider = SpatialTestEvents2D.Bind(space, colliderObject, new object());
            space.Update(0.02f);
            Assert.That(body.gravityScale, Is.EqualTo(0.5f));
            Assert.That(body.constraints, Is.EqualTo(U.RigidbodyConstraints2D.FreezeRotation));
            Assert.That(source.includeLayers.value, Is.EqualTo(1 << 6));
            Assert.That(source.excludeLayers.value, Is.EqualTo(1 << 7));
            Assert.That(source.layerOverridePriority, Is.EqualTo(9));
            Assert.Throws<InvalidOperationException>(() => agency.CreateColliderObject(source));
            Assert.That(colliderObject.Handle, Is.SameAs(collider));
            Assert.That(agency.Space, Is.SameAs(space));
            collider.Dispose();
            Assert.That(colliderObject.IsValid, Is.True);
            Assert.That(colliderObject.Handle, Is.Null);
            colliderObject.Dispose();
            yield return null;
            Assert.That(source && body && source.gameObject, Is.True);
            Assert.That(source.enabled, Is.True);
            Assert.That(source.GetComponents<ColliderObject2DUnity>(), Is.Empty);
            var rebound = SpatialTestEvents2D.Create(callbacks => space.BindSource(source, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            Assert.That(rebound.IsValid, Is.True);
            space.Dispose();
            Assert.That(agency.IsValid, Is.True);
            Assert.That(agency.Space, Is.Null);
        }

        [UnityTest]
        public IEnumerator OwnedInjectedColliderRemovesOnlyItsComponent()
        {
            var scene = AddScene();
            var source = Box(scene);
            var host = source.gameObject;
            var agency = Agency(scene);
            using var space = SpatialUnityWorlds.Connect(agency);
            var colliderObject = agency.CreateColliderObject(source);
            var collider = SpatialTestEvents2D.Bind(space, colliderObject, new object());
            collider.Dispose();
            yield return null;
            Assert.That(source != null, Is.True, "Disposing the handle leaves the object.");
            colliderObject.Dispose();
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
            var colliderObject = agency.CreateColliderObject(source);
            using var space = SpatialUnityWorlds.Connect(agency);
            var collider = SpatialTestEvents2D.Create(callbacks => space.BindCollider(colliderObject, new object(),
                callbacks: callbacks));
            agency.Dispose();
            Assert.That(space.IsValid && collider.IsValid, Is.True);
            Assert.That(space.IsConnected || collider.IsConnected, Is.False);
            for (var frame = 0; frame < 100 && scene.IsValid() && scene.isLoaded; frame++) yield return null;
            Assert.That(scene.IsValid() && scene.isLoaded, Is.False);
        }

        [UnityTest]
        public IEnumerator BorrowedLocalPhysicsSceneKeepsItsOwnerAfterDisposal()
        {
            var scene = AddScene(true);
            var source = Box(scene);
            var agency = Agency(scene, SpatialOwnership.Borrowed);
            using var space = SpatialUnityWorlds.Connect(agency);
            SpatialTestEvents2D.Create(callbacks => space.BindSource(source, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            space.Dispose();
            agency.Dispose();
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
            using var space = SpatialUnityWorlds.Connect(agency);
            var first = SpatialTestEvents2D.Create(callbacks => space.BindSource(sensor, new object(),
                SpatialOwnership.Borrowed, callbacks: callbacks));
            var second = SpatialTestEvents2D.Create(callbacks => space.BindSource(other, new object(),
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
        public IEnumerator ExternalUpdatePrunesUnboundColliderObjectsWithoutAdvancingPhysics()
        {
            var scene = AddScene();
            var source = Box(scene);
            var agency = Agency(scene);
            var colliderObject = agency.CreateColliderObject(source, SpatialOwnership.Borrowed);
            using var space = SpatialUnityWorlds.Connect(agency);
            U.Object.Destroy(source);
            yield return null;
            Assert.That(colliderObject.IsDisposed, Is.False);
            space.Update(0.02f);
            Assert.That(colliderObject.IsDisposed, Is.True);
            Assert.That(space.IsValid, Is.True);
        }

        [Test]
        public void DefaultPhysicsSceneRejectsOwnershipAndManualAdvancement()
        {
            Assert.Throws<ArgumentException>(() => CollisionAgency2DUnity.Create(
                U.Physics2D.defaultPhysicsScene, SpatialOwnership.Owned));
            Assert.Throws<NotSupportedException>(() => CollisionAgency2DUnity.Create(
                U.Physics2D.defaultPhysicsScene, simulationMode: SpatialSimulationMode.Manual));
        }

        [Test]
        public void PhysicalBoundsStopMovingBodiesUntilCleared()
        {
            var scene = AddScene(true);
            var source = Box(scene);
            var body = source.gameObject.AddComponent<U.Rigidbody2D>();
            body.gravityScale = 0f;
            var agency = Agency(scene, SpatialOwnership.Borrowed, SpatialSimulationMode.Manual);
            using var space = SpatialUnityWorlds.Connect(agency);
            space.BindSource(source, new object(), SpatialOwnership.Borrowed);
            space.SetBounds(new SpatialBounds<N.Vector2>(-N.Vector2.One, N.Vector2.One),
                SpatialBoundsMode.Physical);
            MoveRight();
            Assert.That(body.position.x, Is.InRange(0.4f, 0.6f));
            space.ClearBounds();
            MoveRight();
            Assert.That(body.position.x, Is.GreaterThan(1.2f));
            Assert.That(agency.ColliderObjects.Count, Is.EqualTo(1));

            void MoveRight()
            {
#if UNITY_6000_0_OR_NEWER
                body.linearVelocity = U.Vector2.right * 2f;
#else
                body.velocity = U.Vector2.right * 2f;
#endif
                for (var step = 0; step < 25; step++) space.Update(0.02f);
            }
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
            using var space = SpatialUnityWorlds.Connect(agency);
            var collider = SpatialTestEvents2D.Create(callbacks => space.BindSource(source, new object(),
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
            Assert.Throws<NotSupportedException>(() => agency.CreateColliderObject(source));
            var foreign = Box(foreignScene);
            Assert.Throws<ArgumentException>(() => agency.CreateColliderObject(foreign));
            Assert.That(source && foreign, Is.True);
        }
    }
}
#endif
