#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using U = UnityEngine;

namespace BlackThunder.UniEngine.Tests
{
    public partial class SpatialUnityAgency2DTests
    {
        private CollisionAgency2DUnity Attach(Scene scene, bool active = true)
        {
            var manager = new U.GameObject("manager");
            manager.SetActive(active);
            SceneManager.MoveGameObjectToScene(manager, scene);
            var agency = manager.AddComponent<CollisionAgency2DUnity>();
            _agencies.Add(agency);
            return agency;
        }

        [UnityTest]
        public IEnumerator DirectAttachmentKeepsManagerAndRejectsReuseAfterSpaceDisposal()
        {
            var scene = AddScene(true);
            var agency = Attach(scene);
            var manager = agency.gameObject;
            var physics = U.PhysicsSceneExtensions2D.GetPhysicsScene2D(scene);
            Assert.Throws<InvalidOperationException>(() => CollisionAgency2DUnity.Create(physics));
            Assert.That(agency.Source, Is.EqualTo(physics));
            Assert.That(agency.Ownership, Is.EqualTo(SpatialOwnership.Borrowed));
            Assert.That(agency.SimulationMode, Is.EqualTo(SpatialSimulationMode.External));
            // An unconnected agency keeps the request until a space connects and reads it.
            Assert.DoesNotThrow(() => agency.ApplyBounds());

            using var space = SpatialUnityWorlds.Connect(manager.GetComponent<CollisionAgency2DUnity>());
            Assert.That(space.Agency, Is.SameAs(agency));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.None));
            Assert.Throws<InvalidOperationException>(() => SpatialUnityWorlds.Connect(agency));
            var colliderObject = agency.CreateColliderObject(Box(scene), SpatialOwnership.Borrowed);
            var handle = space.BindCollider(colliderObject, new object());
            Assert.That(colliderObject.Agency, Is.SameAs(agency));
            Assert.That(agency.ColliderObjects, Does.Contain(colliderObject));
            agency.enabled = false;
            manager.SetActive(false);
            yield return null;
            Assert.That(space.IsValid && handle.IsValid, Is.True);
            manager.SetActive(true);
            agency.enabled = true;
            space.Update(0.02f);

            var releases = 0;
            agency.Disposed += () => releases++;
            space.Dispose();
            agency.Dispose();
            yield return null;
            Assert.That(releases, Is.EqualTo(1));
            Assert.That(scene.isLoaded && manager && agency, Is.True);
            Assert.That(manager.GetComponent<CollisionAgency2DUnity>(), Is.SameAs(agency));
            Assert.That(agency.IsDisposed && colliderObject.IsDisposed && handle.IsDisposed, Is.True);
            Assert.That(agency.ColliderObjects, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => SpatialUnityWorlds.Connect(agency));
            Assert.Throws<ObjectDisposedException>(() => agency.ApplyBounds());
            Assert.Throws<ObjectDisposedException>(() => agency.CreateUnityCollider<U.BoxCollider2D>());
            using var replacement = CollisionAgency2DUnity.Create(physics, SpatialOwnership.Borrowed);
            Assert.That(replacement.IsValid, Is.True);
        }

        [UnityTest]
        public IEnumerator DestroyingAgencyComponentDisconnectsSpaceAndDisposesUnboundCollider()
        {
            var scene = AddScene();
            var agency = Attach(scene);
            var manager = agency.gameObject;
            var source = Box(scene);
            var colliderObject = agency.CreateColliderObject(source, SpatialOwnership.Borrowed);
            using var space = SpatialUnityWorlds.Connect(agency);
            var disposed = 0;
            var disconnected = 0;
            space.Disposed += () => disposed++;
            space.Disconnected += () => disconnected++;
            U.Object.Destroy(agency);
            yield return null;
            Assert.That(agency == null && manager && source, Is.True);
            Assert.That(space.IsValid && !space.IsConnected && colliderObject.IsDisposed, Is.True);
            Assert.That((disposed, disconnected), Is.EqualTo((0, 1)));
            Assert.DoesNotThrow(() => space.Update(0.02f));
        }

        [UnityTest]
        public IEnumerator EarlyConnectionSurvivesAwakeAndAgencyDisposalOnlyDisconnects()
        {
            var agency = Attach(AddScene(true), false);
            using var space = SpatialUnityWorlds.Connect(agency);
            agency.gameObject.SetActive(true);
            yield return null;
            Assert.That(space.IsValid, Is.True);
            var handle = space.BindCollider(agency.CreateUnityCollider<U.BoxCollider2D>(), new object());
            var releases = 0;
            space.Disposed += () => releases++;
            agency.Dispose();
            Assert.That(space.IsValid && handle.IsValid, Is.True);
            Assert.That(space.IsConnected || handle.IsConnected, Is.False);
            space.Dispose();
            yield return null;
            Assert.That(agency && agency.gameObject, Is.True);
            Assert.That(agency.IsDisposed && space.IsDisposed && handle.IsDisposed, Is.True);
            Assert.That(releases, Is.EqualTo(1));
            Assert.That(agency.Space, Is.Null);
            Assert.Throws<ObjectDisposedException>(() => agency.Connect(space));
        }

        [UnityTest]
        public IEnumerator DestroyingANeverActivatedManagerAllowsAnotherAgencyInTheSameWorld()
        {
            var scene = AddScene(true);
            var agency = Attach(scene, false);
            using var space = SpatialUnityWorlds.Connect(agency);
            U.Object.Destroy(agency.gameObject);
            yield return null;
            using var replacement = CollisionAgency2DUnity.Create(scene, SpatialOwnership.Borrowed);
            Assert.That(space.IsValid && !space.IsConnected && agency.IsDisposed, Is.True);
            Assert.That(replacement.IsValid && scene.isLoaded, Is.True);
        }

        [UnityTest]
        public IEnumerator FactoriesOwnOnlyTheirDedicatedHostsAndIndependentWorlds()
        {
            using var first = CollisionAgency2DUnity.Create();
            using var second = CollisionAgency2DUnity.Create();
            var host = first.gameObject;
            Assert.That(first.Ownership, Is.EqualTo(SpatialOwnership.Owned));
            Assert.That(first.SimulationMode, Is.EqualTo(SpatialSimulationMode.Manual));
            Assert.That(first.Source, Is.Not.EqualTo(second.Source));
            var scene = AddScene(true);
            var borrowed = Agency(scene, SpatialOwnership.Borrowed);
            var otherHost = borrowed.gameObject;
            first.Dispose();
            borrowed.Dispose();
            yield return null;
            Assert.That(host == null && otherHost == null, Is.True);
            Assert.That(scene.isLoaded && second.IsValid, Is.True);
        }
    }

    public partial class SpatialUnityAgency3DTests
    {
        private CollisionAgency3DUnity Attach(Scene scene, bool active = true)
        {
            var manager = new U.GameObject("manager");
            manager.SetActive(active);
            SceneManager.MoveGameObjectToScene(manager, scene);
            var agency = manager.AddComponent<CollisionAgency3DUnity>();
            _agencies.Add(agency);
            return agency;
        }

        [UnityTest]
        public IEnumerator DirectAttachmentKeepsManagerAndRejectsReuseAfterSpaceDisposal()
        {
            var scene = AddScene(true);
            var agency = Attach(scene);
            var manager = agency.gameObject;
            var physics = U.PhysicsSceneExtensions.GetPhysicsScene(scene);
            Assert.Throws<InvalidOperationException>(() => CollisionAgency3DUnity.Create(physics));
            Assert.That(agency.Source, Is.EqualTo(physics));
            Assert.That(agency.Ownership, Is.EqualTo(SpatialOwnership.Borrowed));
            Assert.That(agency.SimulationMode, Is.EqualTo(SpatialSimulationMode.External));
            // An unconnected agency keeps the request until a space connects and reads it.
            Assert.DoesNotThrow(() => agency.ApplyBounds());

            using var space = SpatialUnityWorlds.Connect(manager.GetComponent<CollisionAgency3DUnity>());
            Assert.That(space.Agency, Is.SameAs(agency));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.None));
            Assert.Throws<InvalidOperationException>(() => SpatialUnityWorlds.Connect(agency));
            var colliderObject = agency.CreateColliderObject(Box(scene), SpatialOwnership.Borrowed);
            var handle = space.BindCollider(colliderObject, new object());
            Assert.That(colliderObject.Agency, Is.SameAs(agency));
            Assert.That(agency.ColliderObjects, Does.Contain(colliderObject));
            agency.enabled = false;
            manager.SetActive(false);
            yield return null;
            Assert.That(space.IsValid && handle.IsValid, Is.True);
            manager.SetActive(true);
            agency.enabled = true;
            space.Update(0.02f);

            var releases = 0;
            agency.Disposed += () => releases++;
            space.Dispose();
            agency.Dispose();
            yield return null;
            Assert.That(releases, Is.EqualTo(1));
            Assert.That(scene.isLoaded && manager && agency, Is.True);
            Assert.That(manager.GetComponent<CollisionAgency3DUnity>(), Is.SameAs(agency));
            Assert.That(agency.IsDisposed && colliderObject.IsDisposed && handle.IsDisposed, Is.True);
            Assert.That(agency.ColliderObjects, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => SpatialUnityWorlds.Connect(agency));
            Assert.Throws<ObjectDisposedException>(() => agency.ApplyBounds());
            Assert.Throws<ObjectDisposedException>(() => agency.CreateUnityCollider<U.BoxCollider>());
            using var replacement = CollisionAgency3DUnity.Create(physics, SpatialOwnership.Borrowed);
            Assert.That(replacement.IsValid, Is.True);
        }

        [UnityTest]
        public IEnumerator DestroyingAgencyComponentDisconnectsSpaceAndDisposesUnboundCollider()
        {
            var scene = AddScene();
            var agency = Attach(scene);
            var manager = agency.gameObject;
            var source = Box(scene);
            var colliderObject = agency.CreateColliderObject(source, SpatialOwnership.Borrowed);
            using var space = SpatialUnityWorlds.Connect(agency);
            var disposed = 0;
            var disconnected = 0;
            space.Disposed += () => disposed++;
            space.Disconnected += () => disconnected++;
            U.Object.Destroy(agency);
            yield return null;
            Assert.That(agency == null && manager && source, Is.True);
            Assert.That(space.IsValid && !space.IsConnected && colliderObject.IsDisposed, Is.True);
            Assert.That((disposed, disconnected), Is.EqualTo((0, 1)));
            Assert.DoesNotThrow(() => space.Update(0.02f));
        }

        [UnityTest]
        public IEnumerator EarlyConnectionSurvivesAwakeAndAgencyDisposalOnlyDisconnects()
        {
            var agency = Attach(AddScene(true), false);
            using var space = SpatialUnityWorlds.Connect(agency);
            agency.gameObject.SetActive(true);
            yield return null;
            Assert.That(space.IsValid, Is.True);
            var handle = space.BindCollider(agency.CreateUnityCollider<U.BoxCollider>(), new object());
            var releases = 0;
            space.Disposed += () => releases++;
            agency.Dispose();
            Assert.That(space.IsValid && handle.IsValid, Is.True);
            Assert.That(space.IsConnected || handle.IsConnected, Is.False);
            space.Dispose();
            yield return null;
            Assert.That(agency && agency.gameObject, Is.True);
            Assert.That(agency.IsDisposed && space.IsDisposed && handle.IsDisposed, Is.True);
            Assert.That(releases, Is.EqualTo(1));
            Assert.That(agency.Space, Is.Null);
            Assert.Throws<ObjectDisposedException>(() => agency.Connect(space));
        }

        [UnityTest]
        public IEnumerator DestroyingANeverActivatedManagerAllowsAnotherAgencyInTheSameWorld()
        {
            var scene = AddScene(true);
            var agency = Attach(scene, false);
            using var space = SpatialUnityWorlds.Connect(agency);
            U.Object.Destroy(agency.gameObject);
            yield return null;
            using var replacement = CollisionAgency3DUnity.Create(scene, SpatialOwnership.Borrowed);
            Assert.That(space.IsValid && !space.IsConnected && agency.IsDisposed, Is.True);
            Assert.That(replacement.IsValid && scene.isLoaded, Is.True);
        }

        [UnityTest]
        public IEnumerator FactoriesOwnOnlyTheirDedicatedHostsAndIndependentWorlds()
        {
            using var first = CollisionAgency3DUnity.Create();
            using var second = CollisionAgency3DUnity.Create();
            var host = first.gameObject;
            Assert.That(first.Ownership, Is.EqualTo(SpatialOwnership.Owned));
            Assert.That(first.SimulationMode, Is.EqualTo(SpatialSimulationMode.Manual));
            Assert.That(first.Source, Is.Not.EqualTo(second.Source));
            var scene = AddScene(true);
            var borrowed = Agency(scene, SpatialOwnership.Borrowed);
            var otherHost = borrowed.gameObject;
            first.Dispose();
            borrowed.Dispose();
            yield return null;
            Assert.That(host == null && otherHost == null, Is.True);
            Assert.That(scene.isLoaded && second.IsValid, Is.True);
        }
    }
}
#endif
