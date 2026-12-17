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
    public partial class SpatialUnity2DTests
    {
        private CollisionSpace2D _space;
        private readonly List<CollisionSpace2D> _worlds = new();
        private readonly List<CollisionAgency2DUnity> _agencies = new();
        private readonly List<Scene> _scenes = new();


        [SetUp]
        public void SetUp()
        {
            Assert.That(U.Application.isPlaying, Is.True, "Run in a Unity PlayMode test assembly.");
            _space = CollisionWorld();
        }

        private CollisionSpace2D CollisionWorld()
        {
            var agency = CollisionAgency2DUnity.Create();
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

        private static Transform2D Pose(float x = 0f) => new(N.Vector2.UnitX * x, 0f);

        private static Scene SceneOf(CollisionSpace2D world) => world.UnityScene();

        [Test]
        public void ShapeApisAndBindingSelectTheShapeHandleAndPreserveIdentity()
        {
            var box = SpatialTestEvents2D.Create(callbacks => _space.CreateBoxCollider(new object(),
                N.Vector2.One * 2f, callbacks: callbacks));
            var ball = SpatialTestEvents2D.Create(callbacks => _space.CreateCircleCollider(new object(), 2f,
                Pose(10f), callbacks: callbacks));
            var capsule = SpatialTestEvents2D.Create(callbacks => _space.CreateCapsuleCollider(new object(),
                new N.Vector2(1f, 2f), pose: Pose(20f), callbacks: callbacks));
            Assert.That(box, Is.TypeOf<BoxCollider2D>());
            Assert.That(ball, Is.TypeOf<CircleCollider2D>());
            Assert.That(capsule, Is.TypeOf<CapsuleCollider2D>());
            Assert.That(capsule.Source(), Is.TypeOf<U.CapsuleCollider2D>());
            Assert.That(SpatialTestEvents2D.Create(callbacks
                => _space.BindUnityCollider<U.CircleCollider2D>(new object(), Pose(30f), callbacks)),
                Is.TypeOf<CircleCollider2D>());
            foreach (var other in new[]
            {
                _space.BindUnityCollider<U.PolygonCollider2D>(new object(), Pose(40f)),
                _space.BindUnityCollider<U.EdgeCollider2D>(new object(), Pose(50f)),
                _space.BindUnityCollider<U.CustomCollider2D>(new object(), Pose(60f)),
            })
            {
                Assert.That(other, Is.TypeOf<ColliderHandle2D>());
            }
            var source = (U.BoxCollider2D)box.Source();
            box.Layers = 1U << 8;
            box.Enabled = false;
            _space.Update(0.02f);
            Assert.That(source.gameObject.layer, Is.EqualTo(8));
            Assert.That(source.enabled, Is.False);
            Assert.That(source.size, Is.EqualTo(U.Vector2.one * 2f));
            Assert.That(source.gameObject.scene, Is.EqualTo(SceneOf(_space)));
            Assert.That(source.GetComponent<U.Renderer>(), Is.Null);
        }

        [Test]
        public void QueriesGrowAndWorldsAtIdenticalCoordinatesRemainIsolated()
        {
            for (var index = 0; index < 40; index++)
            {
                var collider = SpatialTestEvents2D.Create(callbacks => _space.CreateBoxCollider(new object(),
                    N.Vector2.One, Pose(index * 2f), callbacks: callbacks));
                collider.Layers = 1U << 8;
                collider.IsTrigger = index % 2 == 0;
            }
            var other = CollisionWorld();
            var foreign = SpatialTestEvents2D.Create(callbacks
                => other.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks));
            foreign.Layers = 1U << 8;
            _space.Update(0.02f);
            other.Update(0.02f);
            Assert.That(SceneOf(_space), Is.Not.EqualTo(SceneOf(other)));
            var all = _space.OverlapCircle(N.Vector2.Zero, 100f, new SpatialQueryFilter(1 << 8, true));
            Assert.That(all.Count, Is.EqualTo(40));
            Assert.That(
                _space.OverlapCircle(N.Vector2.Zero, 100f, new SpatialQueryFilter(1 << 8, false)).Count,
                Is.EqualTo(20));
            Assert.That(_space.OverlapCircle(N.Vector2.Zero, 100f, new SpatialQueryFilter(0, true)), Is.Empty);
            Assert.That(_space.RaycastAll(-N.Vector2.UnitX * 2f, N.Vector2.UnitX, 100f,
                new SpatialQueryFilter(1 << 8, true)).Count, Is.EqualTo(40));
            Assert.That(other.OverlapCircle(N.Vector2.Zero, 100f).Count, Is.EqualTo(1));
            Assert.That(other.OverlapPoint(N.Vector2.Zero), Is.EqualTo(new[] { foreign }));
            Assert.That(_space.OverlapPoint(N.Vector2.Zero).Count, Is.EqualTo(1));
            Assert.That(_space.OverlapPoint(N.Vector2.Zero, new SpatialQueryFilter(1 << 8, false)), Is.Empty);
            Assert.That(_space.OverlapPoint(N.Vector2.UnitX), Is.Empty);
            foreach (var handle in all) Assert.That(handle.Space, Is.SameAs(_space));
        }

        [UnityTest]
        public IEnumerator EventsAreDeliveredByTheSelectedWorldUpdate()
        {
            var other = CollisionWorld();
            var firstEvents = 0;
            var secondEvents = 0;

            foreach (var world in new[] { _space, other })
            {
                var sensor = SpatialTestEvents2D.Create(callbacks => world.CreateBoxCollider(new object(),
                    N.Vector2.One, callbacks: callbacks));
                sensor.IsTrigger = true;
                SpatialTestEvents2D.For(sensor).TriggerEnter += _ =>
                {
                    if (ReferenceEquals(world, other)) secondEvents++;
                    else firstEvents++;
                };
                SpatialTestEvents2D.Create(callbacks => world.CreateBoxCollider(new object(), N.Vector2.One,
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
            var globalGravity = U.Physics2D.gravity;
            var globalIgnored = U.Physics2D.GetIgnoreLayerCollision(8, 9);
            var enabled = CollisionWorld();
            var disabled = CollisionWorld();
            ColliderHandle2D blocked = null;
            var enabledEnters = 0;
            var disabledEnters = 0;
            foreach (var world in new[] { enabled, disabled })
            {
                var sensor = SpatialTestEvents2D.Create(callbacks => world.CreateBoxCollider(new object(),
                    N.Vector2.One, callbacks: callbacks));
                sensor.IsTrigger = true;
                sensor.Layers = 1U << 8;
                SpatialTestEvents2D.For(sensor).TriggerEnter += _ =>
                {
                    if (ReferenceEquals(world, enabled)) enabledEnters++;
                    else disabledEnters++;
                };
                if (ReferenceEquals(world, disabled)) { sensor.Masks = 0U; blocked = sensor; }
                SpatialTestEvents2D.Create(callbacks => world.CreateBoxCollider(new object(), N.Vector2.One,
                    Pose(0.5f), callbacks: callbacks)).Layers = 1U << 9;
                world.Update(0.02f);
            }
            Assert.That(enabledEnters, Is.EqualTo(1));
            Assert.That(disabledEnters, Is.Zero);
            Assert.That(U.Physics2D.gravity, Is.EqualTo(globalGravity));
            Assert.That(U.Physics2D.GetIgnoreLayerCollision(8, 9), Is.EqualTo(globalIgnored));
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
            ColliderHandle2D first = shape == 0 ? SpatialTestEvents2D.Create(callbacks
                => world.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks))
                : shape == 1 ? SpatialTestEvents2D.Create(callbacks => world.CreateCircleCollider(new object(),
                    0.5f, callbacks: callbacks))
                : SpatialTestEvents2D.Create(callbacks => world.CreateCapsuleCollider(new object(),
                    new N.Vector2(1f, 2f), callbacks: callbacks));
            first.IsTrigger = trigger;
            var second = SpatialTestEvents2D.Create(callbacks => world.CreateBoxCollider(new object(),
                N.Vector2.One, Pose(0.5f), callbacks: callbacks));
            var enters = 0;
            var exits = 0;
            var secondEvents = 0;
            void Enter(CollisionPair<Vector2> pair)
            {
                Assert.That(pair.Other(first), Is.SameAs(second));
                Assert.Throws<InvalidOperationException>(() => world.Update(0.02f));
                // Mutation is safe because delivery occurs after the native step.
                SpatialTestEvents2D.Create(callbacks => world.CreateBoxCollider(new object(), N.Vector2.One,
                    Pose(100f), callbacks: callbacks)).Dispose();
                enters++;
            }
            if (trigger)
            {
                SpatialTestEvents2D.For(first).TriggerEnter += Enter;
                SpatialTestEvents2D.For(first).TriggerExit += _ => exits++;
                SpatialTestEvents2D.For(second).TriggerEnter += _ => secondEvents++;
            }
            else
            {
                SpatialTestEvents2D.For(first).CollisionEnter += Enter;
                SpatialTestEvents2D.For(first).CollisionExit += _ => exits++;
                SpatialTestEvents2D.For(second).CollisionEnter += _ => secondEvents++;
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
            var sensor = SpatialTestEvents2D.Create(callbacks => world.CreateBoxCollider(new object(),
                N.Vector2.One, callbacks: callbacks));
            sensor.IsTrigger = true;
            SpatialTestEvents2D.Create(callbacks => world.CreateBoxCollider(new object(), N.Vector2.One, Pose(0.5f),
                callbacks: callbacks));
            var enters = 0;
            SpatialTestEvents2D.For(sensor).TriggerEnter += _ => enters++;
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
            var sensor = SpatialTestEvents2D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks));
            sensor.IsTrigger = true;
            SpatialTestEvents2D.Create(callbacks => _space.CreateBoxCollider(new object(), N.Vector2.One,
                Pose(0.5f), callbacks: callbacks));
            var enters = 0;
            var exits = 0;
            SpatialTestEvents2D.For(sensor).TriggerEnter += _ => enters++;
            SpatialTestEvents2D.For(sensor).TriggerExit += _ => exits++;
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
            var collider = SpatialTestEvents2D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks));
            _space.Update(0.02f);
            Assert.That(_space.OverlapCircle(N.Vector2.Zero, 2f)[0], Is.SameAs(collider));
            Assert.That(_space.OverlapCircle(N.Vector2.Zero, 2f)[0], Is.SameAs(collider));
            var injected = new U.GameObject("unconnected probe");
            SceneManager.MoveGameObjectToScene(injected, collider.Source().gameObject.scene);
            injected.AddComponent<U.BoxCollider2D>();
            _space.Update(0.02f);
            Assert.That(_space.OverlapCircle(N.Vector2.Zero, 2f), Is.EqualTo(new[] { collider }));
        }

        [Test]
        public void UnsupportedCompositeIsRejectedWithoutLeavingAnObject()
        {
            var scene = _scenes[0];
            var before = scene.rootCount;
            Assert.Throws<NotSupportedException>(() => SpatialTestEvents2D.Create(callbacks
                => _space.BindUnityCollider<U.CompositeCollider2D>(new object(), callbacks: callbacks)));
            Assert.That(scene.rootCount, Is.EqualTo(before));
            Assert.That(_space.IsValid, Is.True);
        }

        [Test]
        public void MovingTheSourceToAnotherWorldDisconnectsTheHandle()
        {
            var other = CollisionWorld();
            var collider = SpatialTestEvents2D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks));
            var colliderObject = collider.ColliderObject;
            var source = collider.Source();
            var disposed = 0;
            var disconnected = 0;
            SpatialTestEvents2D.For(collider).Disposed += () => disposed++;
            SpatialTestEvents2D.For(collider).Disconnected += () => disconnected++;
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
            var sensor = SpatialTestEvents2D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks));
            var source = sensor.Source();
            source.gameObject.AddComponent<U.BoxCollider2D>();
            sensor.IsTrigger = true;
            Assert.Throws<NotSupportedException>(() => _space.Update(0.02f));
            Assert.That(sensor.IsDisposed, Is.False);
            Assert.That(sensor.IsConnected, Is.False);
            Assert.That(source.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator DisposeIsImmediateAndNativeDestructionDisconnectsOnUpdate()
        {
            var first = SpatialTestEvents2D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks));
            var firstSource = first.Source();
            var disposed = 0;
            SpatialTestEvents2D.For(first).Disposed += () => disposed++;
            first.Dispose();
            Assert.That(first.IsDisposed, Is.True);
            Assert.That(firstSource != null, Is.True);
            Assert.That(firstSource.enabled, Is.False);
            Assert.That(disposed, Is.EqualTo(1));
            yield return null;
            Assert.That(firstSource == null, Is.True);
            var second = SpatialTestEvents2D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks));
            var disconnected = 0;
            SpatialTestEvents2D.For(second).Disconnected += () => disconnected++;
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
            var collider = SpatialTestEvents2D.Create(callbacks => _space.CreateBoxCollider(new object(),
                N.Vector2.One, callbacks: callbacks));
            var agency = _space.UnityAgency();
            var scene = SceneOf(_space);
            var childEvents = 0;
            var worldEvents = 0;
            SpatialTestEvents2D.For(collider).Disposed += () => childEvents++;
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
            var collider = SpatialTestEvents2D.Create(callbacks
                => _space.CreateBoxCollider(new object(), N.Vector2.One, callbacks: callbacks));
            var host = collider.Source().gameObject;
            Assert.That(host.GetComponents<ColliderObject2DUnity>().Length, Is.EqualTo(1));
            collider.Dispose();
            yield return null;
            Assert.That(host == null, Is.True);
        }

        [UnityTest]
        public IEnumerator ExternalSceneUnloadDisconnectsTheWorld()
        {
            var collider = SpatialTestEvents2D.Create(callbacks => _space.CreateBoxCollider(new object(),
                N.Vector2.One, callbacks: callbacks));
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
