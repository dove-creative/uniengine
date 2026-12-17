#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System.Numerics;
using System;
using System.Collections;
using System.Collections.Generic;
using BlackThunder.UniEngine.Objects;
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
    public partial class SpatialUnity3DTests
    {
        private CollisionSpace3D _space;
        private readonly List<CollisionSpace3D> _worlds = new();
        private readonly List<CollisionAgency3DUnity> _agencies = new();
        private readonly List<Scene> _scenes = new();


        [SetUp]
        public void SetUp()
        {
            Assert.That(U.Application.isPlaying, Is.True, "Run in a Unity PlayMode test assembly.");
            _space = CollisionWorld();
        }

        private CollisionSpace3D CollisionWorld()
        {
            var agency = CollisionAgency3DUnity.Create();
            _agencies.Add(agency);
            _scenes.Add(agency.gameObject.scene);
            var world = SpatialUnityWorlds.Connect(agency);
            _worlds.Add(world);
            return world;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var world in _worlds) world.Dispose();
            foreach (var agency in _agencies) agency.Dispose();
            for (var frame = 0; frame < 100 && _scenes.Exists(scene => scene.IsValid() && scene.isLoaded); frame++)
                yield return null;
            Assert.That(_scenes.Exists(scene => scene.IsValid() && scene.isLoaded), Is.False);
            _worlds.Clear();
            _agencies.Clear();
            _scenes.Clear();
        }

        private static Transform3D Pose(float x = 0f) => new(N.Vector3.UnitX * x, N.Quaternion.Identity);

        private static Scene SceneOf(CollisionSpace3D world) => world.UnityScene();

        [Test]
        public void ShapeApisAndBindingSelectTheShapeHandleAndPreserveIdentity()
        {
            var box = SpatialTestEvents3D.Create(callbacks => _space.CreateBoxCollider(new object(),
                N.Vector3.One * 2f, callbacks: callbacks));
            var ball = SpatialTestEvents3D.Create(callbacks => _space.CreateSphereCollider(new object(), 2f,
                Pose(10f), callbacks: callbacks));
            var capsule = SpatialTestEvents3D.Create(callbacks => _space.CreateCapsuleCollider(new object(), 0.5f,
                2f, pose: Pose(20f), callbacks: callbacks));
            Assert.That(box, Is.TypeOf<BoxCollider3D>());
            Assert.That(ball, Is.TypeOf<SphereCollider3D>());
            Assert.That(capsule, Is.TypeOf<CapsuleCollider3D>());
            Assert.That(capsule.Source(), Is.TypeOf<U.CapsuleCollider>());
            Assert.That(SpatialTestEvents3D.Create(callbacks
                => _space.BindUnityCollider<U.BoxCollider>(new object(), Pose(30f), callbacks)),
                Is.TypeOf<BoxCollider3D>());
            foreach (var other in new[]
            {
                _space.BindUnityCollider<U.MeshCollider>(new object(), Pose(40f)),
                _space.BindUnityCollider<U.TerrainCollider>(new object(), Pose(50f)),
                _space.BindUnityCollider<U.WheelCollider>(new object(), Pose(60f)),
            })
            {
                Assert.That(other, Is.TypeOf<ColliderHandle3D>());
            }
            var source = (U.BoxCollider)box.Source();
            box.Layers = 1U << 8;
            box.Enabled = false;
            _space.Update(0.02f);
            Assert.That(source.gameObject.layer, Is.EqualTo(8));
            Assert.That(source.enabled, Is.False);
            Assert.That(source.size, Is.EqualTo(U.Vector3.one * 2f));
            Assert.That(source.gameObject.scene, Is.EqualTo(SceneOf(_space)));
            Assert.That(source.GetComponent<U.Renderer>(), Is.Null);
        }

        [Test]
        public void QueriesGrowAndWorldsAtIdenticalCoordinatesRemainIsolated()
        {
            for (var index = 0; index < 40; index++)
            {
                var collider = SpatialTestEvents3D.Create(callbacks => _space.CreateBoxCollider(new object(),
                    N.Vector3.One, Pose(index * 2f), callbacks: callbacks));
                collider.Layers = 1U << 8;
                collider.IsTrigger = index % 2 == 0;
            }
            var other = CollisionWorld();
            var foreign = SpatialTestEvents3D.Create(callbacks
                => other.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks));
            foreign.Layers = 1U << 8;
            _space.Update(0.02f);
            other.Update(0.02f);
            Assert.That(SceneOf(_space), Is.Not.EqualTo(SceneOf(other)));
            var all = _space.OverlapSphere(N.Vector3.Zero, 100f, new SpatialQueryFilter(1 << 8, true));
            Assert.That(all.Count, Is.EqualTo(40));
            Assert.That(
                _space.OverlapSphere(N.Vector3.Zero, 100f, new SpatialQueryFilter(1 << 8, false)).Count,
                Is.EqualTo(20));
            Assert.That(_space.OverlapSphere(N.Vector3.Zero, 100f, new SpatialQueryFilter(0, true)), Is.Empty);
            Assert.That(_space.RaycastAll(-N.Vector3.UnitX * 2f, N.Vector3.UnitX, 100f,
                new SpatialQueryFilter(1 << 8, true)).Count, Is.EqualTo(40));
            Assert.That(other.OverlapSphere(N.Vector3.Zero, 100f).Count, Is.EqualTo(1));
            foreach (var handle in all) Assert.That(handle.Space, Is.SameAs(_space));
        }

        [Test]
        public void PointQueriesFindEveryShapeThatContainsThePoint()
        {
            var box = _space.CreateBoxCollider(new object(), N.Vector3.One * 2f);
            var ball = _space.CreateSphereCollider(new object(), 1f, Pose(5f));
            var capsule = _space.CreateCapsuleCollider(new object(), 0.5f, 4f, pose: Pose(10f));
            var trigger = _space.CreateBoxCollider(new object(), N.Vector3.One * 4f, layers: 1U << 8);
            trigger.IsTrigger = true;
            var mouse = new Pointer<N.Vector3>(_space.QueryManager, "mouse");
            _space.Update(0.02f);
            _space.QueryManager.Update();

            // The inside of a shape belongs to it, not only its surface.
            Assert.That(mouse.Hits.Count, Is.EqualTo(2));
            Assert.That(mouse.Hits[0].Collider, Is.SameAs(box));
            Assert.That(mouse.Hits[1].Collider, Is.SameAs(trigger));
            Assert.That(mouse.Hits[1].Distance, Is.Zero);
            Assert.That(_space.OverlapPoint(new N.Vector3(0.9f, 0.9f, 0.9f)), Is.EqualTo(new[] { box, trigger }));
            Assert.That(_space.OverlapPoint(new N.Vector3(1.5f, 0f, 0f)), Is.EqualTo(new[] { trigger }));
            Assert.That(_space.OverlapPoint(N.Vector3.Zero, new SpatialQueryFilter(uint.MaxValue, false)),
                Is.EqualTo(new[] { box }));
            Assert.That(_space.OverlapPoint(N.Vector3.Zero, new SpatialQueryFilter(1U << 8)),
                Is.EqualTo(new[] { trigger }));
            Assert.That(_space.OverlapPoint(new N.Vector3(5.6f, 0.6f, 0f)), Is.EqualTo(new[] { ball }));
            Assert.That(_space.OverlapPoint(new N.Vector3(5.8f, 0.8f, 0f)), Is.Empty);
            Assert.That(_space.OverlapPoint(new N.Vector3(10f, 1.9f, 0f)), Is.EqualTo(new[] { capsule }));
            Assert.That(_space.OverlapPoint(new N.Vector3(10.4f, 1.9f, 0f)), Is.Empty);

            mouse.Position = new N.Vector3(2.1f, 0f, 0f);
            _space.QueryManager.Update();
            Assert.That(mouse.Hits, Is.Empty);
        }

        [UnityTest]
        public IEnumerator EventsAreDeliveredByTheSelectedWorldUpdate()
        {
            var other = CollisionWorld();
            var firstEvents = 0;
            var secondEvents = 0;

            foreach (var world in new[] { _space, other })
            {
                var sensor = SpatialTestEvents3D.Create(callbacks => world.CreateBoxCollider(new object(),
                    N.Vector3.One, callbacks: callbacks));
                sensor.IsTrigger = true;
                SpatialTestEvents3D.For(sensor).TriggerEnter += _ =>
                {
                    if (ReferenceEquals(world, other)) secondEvents++;
                    else firstEvents++;
                };
                SpatialTestEvents3D.Create(callbacks => world.CreateBoxCollider(new object(), N.Vector3.One,
                    Pose(0.5f), callbacks: callbacks));
            }

            yield return new U.WaitForFixedUpdate();
            Assert.That(firstEvents, Is.Zero);
            Assert.That(secondEvents, Is.Zero);
            _space.Update(0.01f);
            Assert.That(firstEvents, Is.EqualTo(1));
            Assert.That(secondEvents, Is.Zero);
            other.Update(0.02f);
            Assert.That(secondEvents, Is.EqualTo(1));
            Assert.That(firstEvents, Is.EqualTo(1));
        }

        [Test]
        public void LayerPoliciesAreIndependentAndKeepGlobalsUnchanged()
        {
            var globalGravity = U.Physics.gravity;
            var globalIgnored = U.Physics.GetIgnoreLayerCollision(8, 9);
            var enabled = CollisionWorld();
            var disabled = CollisionWorld();
            ColliderHandle3D blocked = null;
            var enabledEnters = 0;
            var disabledEnters = 0;
            foreach (var world in new[] { enabled, disabled })
            {
                var sensor = SpatialTestEvents3D.Create(callbacks => world.CreateBoxCollider(new object(),
                    N.Vector3.One, callbacks: callbacks));
                sensor.IsTrigger = true;
                sensor.Layers = 1U << 8;
                SpatialTestEvents3D.For(sensor).TriggerEnter += _ =>
                {
                    if (ReferenceEquals(world, enabled)) enabledEnters++;
                    else disabledEnters++;
                };
                if (ReferenceEquals(world, disabled)) { sensor.Masks = 0U; blocked = sensor; }
                SpatialTestEvents3D.Create(callbacks => world.CreateBoxCollider(new object(), N.Vector3.One,
                    Pose(0.5f), callbacks: callbacks)).Layers = 1U << 9;
                world.Update(0.02f);
            }
            Assert.That(enabledEnters, Is.EqualTo(1));
            Assert.That(disabledEnters, Is.Zero);
            Assert.That(U.Physics.gravity, Is.EqualTo(globalGravity));
            Assert.That(U.Physics.GetIgnoreLayerCollision(8, 9), Is.EqualTo(globalIgnored));
            blocked.Masks = uint.MaxValue;
            disabled.Update(0.02f);
            Assert.That(disabledEnters, Is.EqualTo(1));
        }

        [TestCase(false, 0), TestCase(true, 0)]
        [TestCase(false, 1), TestCase(true, 1)]
        [TestCase(false, 2), TestCase(true, 2)]
        public void CollisionOnlyWorldAutomaticallyReportsNativeTransitions(bool trigger, int shape)
        {
            var world = CollisionWorld();
            ColliderHandle3D first = shape == 0 ? SpatialTestEvents3D.Create(callbacks
                => world.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks))
                : shape == 1 ? SpatialTestEvents3D.Create(callbacks => world.CreateSphereCollider(new object(),
                    0.5f, callbacks: callbacks))
                : SpatialTestEvents3D.Create(callbacks => world.CreateCapsuleCollider(new object(), 0.5f, 2f,
                    callbacks: callbacks));
            first.IsTrigger = trigger;
            var second = SpatialTestEvents3D.Create(callbacks => world.CreateBoxCollider(new object(),
                N.Vector3.One, Pose(0.5f), callbacks: callbacks));
            var enters = 0;
            var exits = 0;
            var secondEvents = 0;
            void Enter(CollisionPair<Vector3> pair)
            {
                Assert.That(pair.Other(first), Is.SameAs(second));
                Assert.Throws<InvalidOperationException>(() => world.Update(0.02f));
                // Mutation is safe because delivery occurs after the native step.
                SpatialTestEvents3D.Create(callbacks => world.CreateBoxCollider(new object(), N.Vector3.One,
                    Pose(100f), callbacks: callbacks)).Dispose();
                enters++;
            }
            if (trigger)
            {
                SpatialTestEvents3D.For(first).TriggerEnter += Enter;
                SpatialTestEvents3D.For(first).TriggerExit += _ => exits++;
                SpatialTestEvents3D.For(second).TriggerEnter += _ => secondEvents++;
            }
            else
            {
                SpatialTestEvents3D.For(first).CollisionEnter += Enter;
                SpatialTestEvents3D.For(first).CollisionExit += _ => exits++;
                SpatialTestEvents3D.For(second).CollisionEnter += _ => secondEvents++;
            }
            world.Update(0.02f);
            world.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
            Assert.That(secondEvents, Is.EqualTo(1));
            second.Pose = Pose(10f);
            world.Update(0.02f);
            Assert.That(exits, Is.EqualTo(1));
            second.Pose = Pose(0.5f);
            world.Update(0.02f);
            Assert.That(enters, Is.EqualTo(2), "Exit and reentry in one frame remain distinct.");
        }

        [Test]
        public void ReenabledSensorCanReportANewNativeEntry()
        {
            var world = CollisionWorld();
            var sensor = SpatialTestEvents3D.Create(callbacks => world.CreateBoxCollider(new object(),
                N.Vector3.One, callbacks: callbacks));
            sensor.IsTrigger = true;
            SpatialTestEvents3D.Create(callbacks => world.CreateBoxCollider(new object(), N.Vector3.One, Pose(0.5f),
                callbacks: callbacks));
            var enters = 0;
            SpatialTestEvents3D.For(sensor).TriggerEnter += _ => enters++;
            world.Update(0.02f);
            sensor.Enabled = false;
            world.Update(0.02f);
            sensor.Enabled = true;
            world.Update(0.02f);
            Assert.That(enters, Is.EqualTo(2));
        }

        [Test]
        public void DeferredDisableAndExternalInactiveStateEndRelationshipsOnce()
        {
            var sensor = SpatialTestEvents3D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks));
            sensor.IsTrigger = true;
            SpatialTestEvents3D.Create(callbacks => _space.CreateBoxCollider(new object(), N.Vector3.One,
                Pose(0.5f), callbacks: callbacks));
            var enters = 0;
            var exits = 0;
            SpatialTestEvents3D.For(sensor).TriggerEnter += _ => enters++;
            SpatialTestEvents3D.For(sensor).TriggerExit += _ => exits++;
            _space.Update(0.02f);
            sensor.Enabled = false;
            sensor.Enabled = true;
            _space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
            Assert.That(exits, Is.Zero);
            sensor.Enabled = false;
            _space.Update(0.02f);
            _space.Update(0.02f);
            Assert.That(exits, Is.EqualTo(1));
            sensor.Enabled = true;
            _space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(2));
            sensor.Source().gameObject.SetActive(false);
            _space.Update(0.02f);
            Assert.That(exits, Is.EqualTo(2));
            Assert.That(sensor.Enabled && sensor.IsValid, Is.True);
        }

        [Test]
        public void QueryResultsReuseExistingHandlesAndIgnoreUnregisteredObjects()
        {
            var collider = SpatialTestEvents3D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks));
            _space.Update(0.02f);
            Assert.That(_space.OverlapSphere(N.Vector3.Zero, 2f)[0], Is.SameAs(collider));
            Assert.That(_space.OverlapSphere(N.Vector3.Zero, 2f)[0], Is.SameAs(collider));
            var injected = new U.GameObject("unconnected probe");
            SceneManager.MoveGameObjectToScene(injected, collider.Source().gameObject.scene);
            injected.AddComponent<U.BoxCollider>();
            _space.Update(0.02f);
            Assert.That(_space.OverlapSphere(N.Vector3.Zero, 2f), Is.EqualTo(new[] { collider }));
        }

        [Test]
        public void MovingTheSourceToAnotherWorldDisconnectsTheHandle()
        {
            var other = CollisionWorld();
            var collider = SpatialTestEvents3D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks));
            var colliderObject = collider.ColliderObject;
            var source = collider.Source();
            var disposed = 0;
            var disconnected = 0;
            SpatialTestEvents3D.For(collider).Disposed += () => disposed++;
            SpatialTestEvents3D.For(collider).Disconnected += () => disconnected++;
            SceneManager.MoveGameObjectToScene(source.gameObject, SceneOf(other));
            Assert.That(collider.IsValid, Is.True);
            Assert.That(collider.IsConnected, Is.False);
            Assert.That((disposed, disconnected), Is.EqualTo((0, 1)));
            Assert.That(colliderObject.IsDisposed, Is.True, "The space created the object, so the handle owned it.");
            Assert.Throws<InvalidOperationException>(() => _ = collider.Pose);
        }

        [Test]
        public void AmbiguousTriggerLayoutsAreRejectedAndDisconnected()
        {
            var sensor = SpatialTestEvents3D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks));
            var source = sensor.Source();
            source.gameObject.AddComponent<U.BoxCollider>();
            sensor.IsTrigger = true;
            Assert.Throws<NotSupportedException>(() => _space.Update(0.02f));
            Assert.That(sensor.IsDisposed, Is.False);
            Assert.That(sensor.IsConnected, Is.False);
            Assert.That(source.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator DisposeIsImmediateAndNativeDestructionDisconnectsOnUpdate()
        {
            var first = SpatialTestEvents3D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks));
            var firstSource = first.Source();
            var disposed = 0;
            SpatialTestEvents3D.For(first).Disposed += () => disposed++;
            first.Dispose();
            Assert.That(first.IsDisposed, Is.True);
            Assert.That(firstSource != null, Is.True);
            Assert.That(firstSource.enabled, Is.False);
            Assert.That(disposed, Is.EqualTo(1));
            yield return null;
            Assert.That(firstSource == null, Is.True);
            var second = SpatialTestEvents3D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks));
            var disconnected = 0;
            SpatialTestEvents3D.For(second).Disconnected += () => disconnected++;
            U.Object.Destroy(second.Source());
            yield return null;
            Assert.That(disconnected, Is.Zero, "Collider-only destruction is observed on access or Update.");
            _space.Update(0.02f);
            Assert.That(disconnected, Is.EqualTo(1));
            Assert.That(second.IsValid && !second.IsConnected, Is.True);
            Assert.Throws<InvalidOperationException>(() => _ = second.Pose);
        }

        [UnityTest]
        public IEnumerator WorldDisposesChildrenBeforeItsEventAndLeavesTheAgencyScene()
        {
            var collider = SpatialTestEvents3D.Create(callbacks => _space.CreateBoxCollider(new object(),
                N.Vector3.One, callbacks: callbacks));
            var agency = _space.UnityAgency();
            var scene = SceneOf(_space);
            var childEvents = 0;
            var worldEvents = 0;
            SpatialTestEvents3D.For(collider).Disposed += () => childEvents++;
            _space.Disposed += () =>
            {
                Assert.That(childEvents, Is.EqualTo(1));
                Assert.That(collider.IsDisposed, Is.True);
                worldEvents++;
            };
            _space.Dispose();
            _space.Dispose();
            Assert.That(worldEvents, Is.EqualTo(1));
            Assert.Throws<ObjectDisposedException>(() => _space.Update(0.02f));
            yield return null;
            Assert.That(agency.IsValid && scene.isLoaded, Is.True);
            agency.Dispose();
            for (var frame = 0; frame < 100 && scene.IsValid() && scene.isLoaded; frame++) yield return null;
            Assert.That(scene.IsValid() && scene.isLoaded, Is.False);
            Assert.That(worldEvents, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator OwnedRelayIsRemovedWithItsCollider()
        {
            var collider = SpatialTestEvents3D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector3.One, callbacks: callbacks));
            var host = collider.Source().gameObject;
            Assert.That(host.GetComponents<ColliderObject3DUnity>().Length, Is.EqualTo(1));
            collider.Dispose();
            yield return null;
            Assert.That(host == null, Is.True);
        }

        [UnityTest]
        public IEnumerator ExternalSceneUnloadDisconnectsTheWorld()
        {
            var collider = SpatialTestEvents3D.Create(callbacks => _space.CreateBoxCollider(new object(),
                N.Vector3.One, callbacks: callbacks));
            var agency = _space.UnityAgency();
            var disposed = 0;
            var disconnected = 0;
            _space.Disposed += () => disposed++;
            _space.Disconnected += () => disconnected++;
            var unload = SceneManager.UnloadSceneAsync(SceneOf(_space));
            while (unload != null && !unload.isDone) yield return null;
            Assert.That(agency.IsValid, Is.False);
            Assert.That(_space.IsValid && collider.IsValid, Is.True);
            Assert.That(_space.IsConnected || collider.IsConnected, Is.False);
            Assert.That((disposed, disconnected), Is.EqualTo((0, 1)));
        }
    }
}
#endif
