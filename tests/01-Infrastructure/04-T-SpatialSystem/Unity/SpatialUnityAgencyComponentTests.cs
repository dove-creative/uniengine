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
            Assert.Throws<InvalidOperationException>(() => agency.ApplyBounds());

            using var space = new CollisionSpace2D(manager.GetComponent<CollisionAgency2DUnity>());
            Assert.That(space.Agency, Is.SameAs(agency));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.None));
            Assert.Throws<InvalidOperationException>(() => new CollisionSpace2D(agency));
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
            Assert.Throws<ObjectDisposedException>(() => new CollisionSpace2D(agency));
            Assert.Throws<ObjectDisposedException>(() => agency.ApplyBounds());
            Assert.Throws<ObjectDisposedException>(() => agency.CreateUnityCollider<U.BoxCollider2D>());
            using var replacement = CollisionAgency2DUnity.Create(physics, SpatialOwnership.Borrowed);
            Assert.That(replacement.IsValid, Is.True);
        }

        [UnityTest]
        public IEnumerator DestroyingAgencyComponentDisposesSpaceAndUnboundCollider()
        {
            var scene = AddScene();
            var agency = Attach(scene);
            var manager = agency.gameObject;
            var source = Box(scene);
            var colliderObject = agency.CreateColliderObject(source, SpatialOwnership.Borrowed);
            using var space = new CollisionSpace2DUnity(agency);
            var releases = 0;
            space.Disposed += () => releases++;
            U.Object.Destroy(agency);
            yield return null;
            Assert.That(agency == null && manager && source, Is.True);
            Assert.That(space.IsDisposed && colliderObject.IsDisposed, Is.True);
            Assert.That(releases, Is.EqualTo(1));
            Assert.Throws<ObjectDisposedException>(() => space.Update(0.02f));
        }

        [UnityTest]
        public IEnumerator EarlyConnectionSurvivesAwakeAndAgencyDisposalEndsBothLifetimes()
        {
            var agency = Attach(AddScene(true), false);
            using var space = new CollisionSpace2D(agency);
            agency.gameObject.SetActive(true);
            yield return null;
            Assert.That(space.IsValid, Is.True);
            var handle = space.BindCollider(agency.CreateUnityCollider<U.BoxCollider2D>(), new object());
            var releases = 0;
            space.Disposed += () => releases++;
            agency.Dispose();
            space.Dispose();
            yield return null;
            Assert.That(agency && agency.gameObject, Is.True);
            Assert.That(agency.IsDisposed && space.IsDisposed && handle.IsDisposed, Is.True);
            Assert.That(releases, Is.EqualTo(1));
            Assert.Throws<ObjectDisposedException>(() => agency.Connect());
        }

        [UnityTest]
        public IEnumerator DestroyingANeverActivatedManagerAllowsAnotherAgencyInTheSameWorld()
        {
            var scene = AddScene(true);
            var agency = Attach(scene, false);
            using var space = new CollisionSpace2D(agency);
            U.Object.Destroy(agency.gameObject);
            yield return null;
            using var replacement = CollisionAgency2DUnity.Create(scene, SpatialOwnership.Borrowed);
            Assert.That(space.IsDisposed && agency.IsDisposed, Is.True);
            Assert.That(replacement.IsValid && scene.isLoaded, Is.True);
        }

        [UnityTest]
        public IEnumerator FactoriesOwnOnlyTheirDedicatedHostsAndIndependentWorlds()
        {
            using var first = new CollisionSpace2DUnity();
            using var second = CollisionAgency2DUnity.Create();
            var host = first.Agency.gameObject;
            Assert.That(first.Agency.Ownership, Is.EqualTo(SpatialOwnership.Owned));
            Assert.That(first.Agency.SimulationMode, Is.EqualTo(SpatialSimulationMode.Manual));
            Assert.That(first.Agency.Source, Is.Not.EqualTo(second.Source));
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
            Assert.Throws<InvalidOperationException>(() => agency.ApplyBounds());

            using var space = new CollisionSpace3D(manager.GetComponent<CollisionAgency3DUnity>());
            Assert.That(space.Agency, Is.SameAs(agency));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.None));
            Assert.Throws<InvalidOperationException>(() => new CollisionSpace3D(agency));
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
            Assert.Throws<ObjectDisposedException>(() => new CollisionSpace3D(agency));
            Assert.Throws<ObjectDisposedException>(() => agency.ApplyBounds());
            Assert.Throws<ObjectDisposedException>(() => agency.CreateUnityCollider<U.BoxCollider>());
            using var replacement = CollisionAgency3DUnity.Create(physics, SpatialOwnership.Borrowed);
            Assert.That(replacement.IsValid, Is.True);
        }

        [UnityTest]
        public IEnumerator DestroyingAgencyComponentDisposesSpaceAndUnboundCollider()
        {
            var scene = AddScene();
            var agency = Attach(scene);
            var manager = agency.gameObject;
            var source = Box(scene);
            var colliderObject = agency.CreateColliderObject(source, SpatialOwnership.Borrowed);
            using var space = new CollisionSpace3DUnity(agency);
            var releases = 0;
            space.Disposed += () => releases++;
            U.Object.Destroy(agency);
            yield return null;
            Assert.That(agency == null && manager && source, Is.True);
            Assert.That(space.IsDisposed && colliderObject.IsDisposed, Is.True);
            Assert.That(releases, Is.EqualTo(1));
            Assert.Throws<ObjectDisposedException>(() => space.Update(0.02f));
        }

        [UnityTest]
        public IEnumerator EarlyConnectionSurvivesAwakeAndAgencyDisposalEndsBothLifetimes()
        {
            var agency = Attach(AddScene(true), false);
            using var space = new CollisionSpace3D(agency);
            agency.gameObject.SetActive(true);
            yield return null;
            Assert.That(space.IsValid, Is.True);
            var handle = space.BindCollider(agency.CreateUnityCollider<U.BoxCollider>(), new object());
            var releases = 0;
            space.Disposed += () => releases++;
            agency.Dispose();
            space.Dispose();
            yield return null;
            Assert.That(agency && agency.gameObject, Is.True);
            Assert.That(agency.IsDisposed && space.IsDisposed && handle.IsDisposed, Is.True);
            Assert.That(releases, Is.EqualTo(1));
            Assert.Throws<ObjectDisposedException>(() => agency.Connect());
        }

        [UnityTest]
        public IEnumerator DestroyingANeverActivatedManagerAllowsAnotherAgencyInTheSameWorld()
        {
            var scene = AddScene(true);
            var agency = Attach(scene, false);
            using var space = new CollisionSpace3D(agency);
            U.Object.Destroy(agency.gameObject);
            yield return null;
            using var replacement = CollisionAgency3DUnity.Create(scene, SpatialOwnership.Borrowed);
            Assert.That(space.IsDisposed && agency.IsDisposed, Is.True);
            Assert.That(replacement.IsValid && scene.isLoaded, Is.True);
        }

        [UnityTest]
        public IEnumerator FactoriesOwnOnlyTheirDedicatedHostsAndIndependentWorlds()
        {
            using var first = new CollisionSpace3DUnity();
            using var second = CollisionAgency3DUnity.Create();
            var host = first.Agency.gameObject;
            Assert.That(first.Agency.Ownership, Is.EqualTo(SpatialOwnership.Owned));
            Assert.That(first.Agency.SimulationMode, Is.EqualTo(SpatialSimulationMode.Manual));
            Assert.That(first.Agency.Source, Is.Not.EqualTo(second.Source));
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
