#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SelectionSystem.Unity;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SelectionSystemUnity")]
    public class SelectionUnityTests
    {
        private U.Camera _camera;
        private readonly List<SpatialSpace> _spaces = new();
        private readonly List<Scene> _scenes = new();
        private CollisionSpace2DUnity _space2D;
        private CollisionSpace3DUnity _space3D;

        private class Target
        {
            public ColliderHandle Collider;
            public U.GameObject Source;
        }


        [SetUp]
        public void SetUp()
        {
            Assert.That(U.Application.isPlaying, Is.True);
            _camera = new U.GameObject("Selection test camera").AddComponent<U.Camera>();
            _camera.enabled = false;
            _camera.transform.position = new U.Vector3(0f, 0f, -10f);
            _camera.orthographic = true;
            _camera.orthographicSize = 5f;
            _camera.nearClipPlane = 0.3f;
            _camera.farClipPlane = 50f;
            _camera.pixelRect = new U.Rect(0f, 0f, 800f, 600f);
            _camera.aspect = 4f / 3f;
            _space2D = new CollisionSpace2DUnity();
            _space3D = new CollisionSpace3DUnity();
            _spaces.Add(_space2D);
            _spaces.Add(_space3D);
            // Record the owned scenes even when a test never creates a target in one dimension.
            var probe2D = (BoxCollider2DUnity)_space2D.CreateBoxCollider(new object(), N.Vector2.One);
            var probe3D = (BoxCollider3DUnity)_space3D.CreateBoxCollider(new object(), N.Vector3.One);
            _scenes.Add(probe2D.Source.gameObject.scene);
            _scenes.Add(probe3D.Source.gameObject.scene);
            probe2D.Dispose();
            probe3D.Dispose();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var space in _spaces) space.Dispose();
            if (_camera) U.Object.Destroy(_camera.gameObject);
            for (var i = 0; i < 100 && _scenes.Exists(scene => scene.IsValid() && scene.isLoaded); i++)
                yield return null;
            Assert.That(_scenes.Exists(scene => scene.IsValid() && scene.isLoaded), Is.False);
            _spaces.Clear();
            _scenes.Clear();
        }

        private Target Create(bool twoD, float z = 0f, float x = 0f, uint layers = 1U,
            uint masks = uint.MaxValue, object subject = null)
        {
            subject ??= new object();
            if (twoD)
            {
                var collider = (BoxCollider2DUnity)_space2D.CreateBoxCollider(subject, N.Vector2.One * 2f,
                    new Transform2D(new N.Vector2(x, 0f), 0f), layers: layers, masks: masks);
                collider.Source.transform.position = new U.Vector3(x, 0f, z);
                U.Physics2D.SyncTransforms();
                return new Target { Collider = collider, Source = collider.Source.gameObject };
            }
            else
            {
                var collider = (BoxCollider3DUnity)_space3D.CreateBoxCollider(subject, N.Vector3.One * 2f,
                    new Transform3D(new N.Vector3(x, 0f, z), N.Quaternion.Identity), layers: layers, masks: masks);
                U.Physics.SyncTransforms();
                return new Target { Collider = collider, Source = collider.Source.gameObject };
            }
        }

        private IRaySelector Ray(bool twoD)
        {
            IRaySelector ray = twoD ? new RaySelector2DUnity(_space2D, _camera)
                : new RaySelector3DUnity(_space3D, _camera);
            ray.ScreenPosition = Point(U.Vector3.zero);
            return ray;
        }

        private IRectangularSelector Rectangle(bool twoD)
        {
            IRectangularSelector rect = twoD ? new RectangularSelector2DUnity(_space2D, _camera)
                : new RectangularSelector3DUnity(_space3D, _camera);
            var point = Point(U.Vector3.zero);
            rect.Start = point - new N.Vector2(10f, 10f);
            rect.End = point + new N.Vector2(10f, 10f);
            return rect;
        }

        private N.Vector2 Point(U.Vector3 world)
        {
            var value = _camera.WorldToScreenPoint(world);
            return new N.Vector2(value.x, value.y);
        }

        [TestCase(false), TestCase(true)]
        public void PhysicalBoundsAreExcludedFromScreenQueries(bool twoD)
        {
            if (twoD)
            {
                _space2D.SetBounds(new SpatialBounds<N.Vector2>(-N.Vector2.One, N.Vector2.One),
                    SpatialBoundsMode.Physical);
                _space2D.Update(0.02f);
            }
            else
            {
                _space3D.SetBounds(new SpatialBounds<N.Vector3>(-N.Vector3.One, N.Vector3.One),
                    SpatialBoundsMode.Physical);
                _space3D.Update(0.02f);
            }
            var ray = Ray(twoD);
            if (twoD) ray.ScreenPosition = Point(new U.Vector3(1.5f, 0f, 0f));
            var rectangle = Rectangle(twoD);
            rectangle.Start = Point(new U.Vector3(-3f, -3f, 0f));
            rectangle.End = Point(new U.Vector3(3f, 3f, 0f));
            Assert.That(ray.Select(), Is.Empty);
            Assert.That(rectangle.Select(), Is.Empty);

            var target = Create(twoD, z: 3f, x: twoD ? 1.5f : 0f);
            Assert.That(ray.Select(), Is.EqualTo(new[] { target.Collider }));
            Assert.That(rectangle.Select(), Is.EqualTo(new[] { target.Collider }));
        }

        [TestCase(false), TestCase(true)]
        public void RayCyclesSeparateCollidersWithTheSameSubjectAndSkipsFilteredOccluders(bool twoD)
        {
            var front = Create(twoD);
            var middle = Create(twoD, 3f, subject: front.Collider.Subject);
            var back = Create(twoD, 6f);
            Create(twoD, -3f, masks: 0U);
            var ray = Ray(twoD);
            Assert.That(ray.Select(), Is.EqualTo(new[] { front.Collider }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { middle.Collider }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { back.Collider }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { front.Collider }));
            front.Collider.Dispose();
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { middle.Collider }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { back.Collider }));
            middle.Collider.Dispose();
            back.Collider.Dispose();
            Assert.That(ray.SelectNext(), Is.Empty);
        }

        [TestCase(false), TestCase(true)]
        public void BothSidesOfLayerMaskFilterAreRequired(bool twoD)
        {
            var first = Create(twoD, layers: 1U << 1, masks: 1U << 3);
            var second = Create(twoD, 3f, layers: 1U << 2, masks: 1U << 4);
            var ray = Ray(twoD);
            ray.Masks = (1U << 1) | (1U << 2);
            ray.Layers = 1U << 3;
            Assert.That(ray.Select(), Is.EqualTo(new[] { first.Collider }));
            ray.Layers = 1U << 4;
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { second.Collider }));
            ray.Masks = 1U << 1;
            Assert.That(ray.Select(), Is.Empty);
            var rect = Rectangle(twoD);
            rect.Layers = 1U << 4;
            rect.Masks = 1U << 2;
            Assert.That(rect.Select(), Is.EqualTo(new[] { second.Collider }));
        }

        [Test]
        public void Ray2DReturnsTheNativePointForAnIndependentSnapCollider()
        {
            var colliderObject = _space2D.Agency.CreateUnityCollider<U.BoxCollider2D>();
            using var snap = new SnapHandle<N.Vector2>(_space2D, colliderObject, new object(),
                point => new N.Vector2(point.X, 1f));
            var ray = new RaySelector2DUnity(_space2D, _camera)
            {
                ScreenPosition = Point(new U.Vector3(0.2f, 0.1f, 0f)),
            };
            U.Physics2D.SyncTransforms();
            Assert.That(ray.Select(), Is.EqualTo(new[] { snap }));
            Assert.That(ray.Hit.Value.Point.X, Is.EqualTo(0.2f).Within(0.001f));
            Assert.That(snap.GetDesiredPoint(ray.Hit.Value.Point).Y, Is.EqualTo(1f));
            Assert.That(snap.Collisions, Is.Empty);
            Assert.That(Rectangle(true).Select(), Does.Contain(snap));
            _space2D.CreateBoxCollider(new object(), N.Vector2.One,
                new Transform2D(new N.Vector2(0.75f, 0f), 0f));
            _space2D.Update(0.02f);
            Assert.That(snap.Collisions.Count, Is.EqualTo(1));
            Assert.That(snap.Collisions[0].ContactPoints.Count, Is.GreaterThan(0));
            using var system = new SelectionSystem.SelectionSystem();
            system.Select(new[] { snap });
            snap.Dispose();
            Assert.That(system.Selections, Is.Empty);
            Assert.That(colliderObject.IsValid, Is.False);
        }

        [Test]
        public void Ray3DReturnsTheNativePointForAnIndependentSnapCollider()
        {
            var colliderObject = _space3D.Agency.CreateUnityCollider<U.BoxCollider>();
            using var snap = new SnapHandle<N.Vector3>(_space3D, colliderObject, new object(),
                point => new N.Vector3(point.X, 1f, point.Z));
            var ray = new RaySelector3DUnity(_space3D, _camera)
            {
                ScreenPosition = Point(new U.Vector3(0.2f, 0.1f, 0f)),
            };
            U.Physics.SyncTransforms();
            Assert.That(ray.Select(), Is.EqualTo(new[] { snap }));
            Assert.That(ray.Hit.Value.Point.X, Is.EqualTo(0.2f).Within(0.001f));
            Assert.That(ray.Hit.Value.Point.Z, Is.EqualTo(-0.5f).Within(0.001f));
            Assert.That(snap.GetDesiredPoint(ray.Hit.Value.Point).Y, Is.EqualTo(1f));
            Assert.That(snap.Collisions, Is.Empty);
            Assert.That(Rectangle(false).Select(), Does.Contain(snap));
            _space3D.CreateBoxCollider(new object(), N.Vector3.One,
                new Transform3D(new N.Vector3(0.75f, 0f, 0f), N.Quaternion.Identity));
            _space3D.Update(0.02f);
            Assert.That(snap.Collisions.Count, Is.EqualTo(1));
            Assert.That(snap.Collisions[0].ContactPoints.Count, Is.GreaterThan(0));
            using var system = new SelectionSystem.SelectionSystem();
            system.Select(new[] { snap });
            snap.Dispose();
            Assert.That(system.Selections, Is.Empty);
            Assert.That(colliderObject.IsValid, Is.False);
        }

        [TestCase(false, false), TestCase(false, true), TestCase(true, false), TestCase(true, true)]
        public void RectangleIncludesPartialBoundsAndHiddenObjects(bool twoD, bool perspective)
        {
            _camera.orthographic = !perspective;
            var first = Create(twoD);
            var second = Create(twoD, 3f);
            var third = Create(twoD, 6f, subject: first.Collider.Subject);
            Create(twoD, x: 8f);
            var rect = Rectangle(twoD);
            Assert.That(rect.Select(), Is.EquivalentTo(new[] { first.Collider, second.Collider, third.Collider }));
            Assert.That(rect, Is.Not.InstanceOf<IRaySelector>());
            // Only a thin strip of the first box overlaps; its center lies outside the rectangle.
            rect.Start = Point(new U.Vector3(0.8f, -0.2f, 0f));
            rect.End = Point(new U.Vector3(1.5f, 0.2f, 0f));
            Assert.That(rect.Select(), Does.Contain(first.Collider));
            var swap = rect.Start;
            rect.Start = rect.End;
            rect.End = swap;
            Assert.That(rect.Select(), Does.Contain(first.Collider));
        }

        [TestCase(false), TestCase(true)]
        public void CameraAndPointChangesRestartRaySequence(bool twoD)
        {
            var first = Create(twoD);
            var second = Create(twoD, 3f);
            var ray = Ray(twoD);
            Assert.That(ray.Select(), Is.EqualTo(new[] { first.Collider }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { second.Collider }));
            _camera.transform.position += U.Vector3.back;
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { first.Collider }));
            ray.ScreenPosition += N.Vector2.One;
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { first.Collider }));
            ray.ScreenPosition = new N.Vector2(-100f, -100f);
            Assert.That(ray.SelectNext(), Is.Empty);
        }

        [TestCase(false), TestCase(true)]
        public void DisabledInactiveAndOutOfDepthTargetsAreExcluded(bool twoD)
        {
            var valid = Create(twoD);
            var inactive = Create(twoD, 3f);
            inactive.Source.SetActive(false);
            Create(twoD, -20f);
            Create(twoD, 100f);
            Assert.That(Rectangle(twoD).Select(), Is.EqualTo(new[] { valid.Collider }));
            if (twoD) ((ColliderHandle2D)valid.Collider).Enabled = false;
            else ((ColliderHandle3D)valid.Collider).Enabled = false;
            Assert.That(Rectangle(twoD).Select(), Is.Empty);
        }

        [Test]
        public void PerspectiveBoundsCrossingNearPlaneRemainSelectable()
        {
            _camera.orthographic = false;
            var target = Create(false, -9.5f);
            Assert.That(Rectangle(false).Select(), Does.Contain(target.Collider));
        }

        [TestCase(false), TestCase(true)]
        public void NativeObjectsOutsideTheConnectedSpaceAreExcluded(bool twoD)
        {
            var own = Create(twoD, 3f);
            U.GameObject outsider;
            if (twoD)
            {
                var other = new CollisionSpace2DUnity();
                _spaces.Add(other);
                var box = (BoxCollider2DUnity)other.CreateBoxCollider(new object(), N.Vector2.One * 3f);
                outsider = box.Source.gameObject;
            }
            else
            {
                var other = new CollisionSpace3DUnity();
                _spaces.Add(other);
                var box = (BoxCollider3DUnity)other.CreateBoxCollider(new object(), N.Vector3.One * 3f);
                outsider = box.Source.gameObject;
            }
            _scenes.Add(outsider.scene);
            U.Physics.SyncTransforms();
            U.Physics2D.SyncTransforms();
            Assert.That(Ray(twoD).Select(), Is.EqualTo(new[] { own.Collider }));
            Assert.That(Rectangle(twoD).Select(), Is.EqualTo(new[] { own.Collider }));
        }

        [TestCase(false), TestCase(true)]
        public void DisposedSpaceRejectsSelection(bool twoD)
        {
            Create(twoD);
            var ray = Ray(twoD);
            var rectangle = Rectangle(twoD);
            if (twoD) _space2D.Dispose();
            else _space3D.Dispose();
            Assert.Throws<ObjectDisposedException>(() => ray.Select());
            Assert.Throws<ObjectDisposedException>(() => rectangle.Select());
        }

        [TestCase(false), TestCase(true)]
        public void DestroyedCameraRejectsSelection(bool twoD)
        {
            Create(twoD);
            var ray = Ray(twoD);
            var rectangle = Rectangle(twoD);
            U.Object.DestroyImmediate(_camera.gameObject);
            Assert.Throws<ObjectDisposedException>(() => ray.Select());
            Assert.Throws<ObjectDisposedException>(() => rectangle.Select());
        }

        [Test]
        public void Ray2DIncludesCandidatesBeyondTheInitialNativeBuffer()
        {
            var targets = new List<ColliderHandle>();
            for (var i = 0; i < 24; i++) targets.Add(Create(true, i).Collider);
            var ray = Ray(true);
            for (var i = 0; i < targets.Count; i++)
                Assert.That(ray.SelectNext(), Is.EqualTo(new[] { targets[i] }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { targets[0] }));
        }
    }
}
#endif
