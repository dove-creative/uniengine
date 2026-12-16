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
        private readonly List<IDisposable> _owners = new();
        private readonly List<Scene> _scenes = new();
        private CollisionSpace2D _space2D;
        private CollisionSpace3D _space3D;

        // Does what an app does every tick: follows the camera and asks the space for a point in 2D or a ray in 3D.
        private class Mouse<TPosition>
        {
            public SpatialQuery<TPosition> Query { get; }
            public N.Vector2 ScreenPosition;
            private readonly U.Camera _camera;


            public Mouse(CollisionSpace<TPosition> space, U.Camera camera, N.Vector2 screenPosition)
            {
                var manager = (object)space.QueryManager;
                var query = manager is QueryManager<N.Vector2> flat
                    ? new Pointer<N.Vector2>(flat, "mouse")
                    : (object)new Ray<N.Vector3>((QueryManager<N.Vector3>)manager, "mouse", default, N.Vector3.UnitZ);
                Query = (SpatialQuery<TPosition>)query;
                _camera = camera;
                ScreenPosition = screenPosition;
            }

            public void Update()
            {
                object query = Query;
                if (query is Pointer<N.Vector2> pointer)
                {
                    var point = UnityScreenProjection.Point(_camera, ScreenPosition);
                    pointer.Enabled = point.HasValue;
                    if (point.HasValue) pointer.Position = point.Value;
                }
                else if (query is Ray<N.Vector3> ray)
                {
                    var projection = UnityScreenProjection.Ray(_camera, ScreenPosition);
                    ray.Enabled = projection.HasValue;
                    if (projection.HasValue) (ray.Origin, ray.Direction, ray.MaxDistance) = projection.Value;
                }

                Query.Manager.Update();
            }
        }

        // Drags a rectangle on the screen. In 2D the app turns its corners into world points, as it does for a click.
        private class Marquee
        {
            public N.Vector2 Start;
            public N.Vector2 End;
            public Selector Selector { get; }
            private readonly U.Camera _camera;


            public Marquee(Selector selector, U.Camera camera) => (Selector, _camera) = (selector, camera);

            public IReadOnlyList<ColliderHandle> Select()
            {
                if (Selector is RectangularSelector2D flat)
                    (flat.Start, flat.End) = (World(Start), World(End));
                else
                {
                    var solid = (RectangularSelector3DUnity)Selector;
                    (solid.Start, solid.End) = (Start, End);
                }

                return Selector.Select();
            }

            private N.Vector2 World(N.Vector2 position) => UnityScreenProjection.Point(_camera, position).Value;
        }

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
            _space2D = Space2D();
            _space3D = Space3D();
        }

        // Spaces are disposed before the agencies that own the scenes.
        private CollisionSpace2D Space2D()
        {
            var agency = CollisionAgency2DUnity.Create();
            _owners.Add(agency);
            _scenes.Add(agency.gameObject.scene);
            var space = SpatialUnityWorlds.Connect(agency);
            _owners.Insert(0, space);
            return space;
        }

        private CollisionSpace3D Space3D()
        {
            var agency = CollisionAgency3DUnity.Create();
            _owners.Add(agency);
            _scenes.Add(agency.gameObject.scene);
            var space = SpatialUnityWorlds.Connect(agency);
            _owners.Insert(0, space);
            return space;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var owner in _owners) owner.Dispose();
            if (_camera) U.Object.Destroy(_camera.gameObject);
            for (var i = 0; i < 100 && _scenes.Exists(scene => scene.IsValid() && scene.isLoaded); i++)
                yield return null;
            Assert.That(_scenes.Exists(scene => scene.IsValid() && scene.isLoaded), Is.False);
            _owners.Clear();
            _scenes.Clear();
        }

        private Target Create(bool twoD, float z = 0f, float x = 0f, uint layers = 1U,
            uint masks = uint.MaxValue, object subject = null)
        {
            subject ??= new object();
            if (twoD)
            {
                var collider = _space2D.CreateBoxCollider(subject, N.Vector2.One * 2f,
                    new Transform2D(new N.Vector2(x, 0f), 0f), layers: layers, masks: masks);
                collider.Source().transform.position = new U.Vector3(x, 0f, z);
                U.Physics2D.SyncTransforms();
                return new Target { Collider = collider, Source = collider.Source().gameObject };
            }
            else
            {
                var collider = _space3D.CreateBoxCollider(subject, N.Vector3.One * 2f,
                    new Transform3D(new N.Vector3(x, 0f, z), N.Quaternion.Identity), layers: layers, masks: masks);
                U.Physics.SyncTransforms();
                return new Target { Collider = collider, Source = collider.Source().gameObject };
            }
        }

        private IRaySelector Ray(bool twoD, U.Vector3 world = default)
        {
            var point = Point(world);
            if (twoD) return new RaySelector2DUnity(_space2D, _camera) { ScreenPosition = point };
            return new RaySelector3DUnity(_space3D, _camera) { ScreenPosition = point };
        }

        private static void MoveRay(IRaySelector ray, N.Vector2 point)
        {
            if (ray is RaySelector2DUnity ray2D) ray2D.ScreenPosition = point;
            else ((RaySelector3DUnity)ray).ScreenPosition = point;
        }

        private Marquee Rectangle(bool twoD)
        {
            var selector = twoD ? new RectangularSelector2D(_space2D)
                : (Selector)new RectangularSelector3DUnity(_space3D, _camera);
            var point = Point(U.Vector3.zero);
            return new Marquee(selector, _camera)
            {
                Start = point - new N.Vector2(10f, 10f),
                End = point + new N.Vector2(10f, 10f),
            };
        }

        private N.Vector2 Point(U.Vector3 world)
        {
            var value = _camera.WorldToScreenPoint(world);
            return new N.Vector2(value.x, value.y);
        }

        private Mouse<TPosition> CreateMouse<TPosition>(CollisionSpace<TPosition> space, U.Vector3 world) =>
            new(space, _camera, Point(world));

        [TestCase(false), TestCase(true)]
        public void AQueryOfTheCameraLivesUntilItsSpaceIsDisposed(bool twoD)
        {
            var target = Create(twoD);
            if (twoD) VerifyQueryLifetime(_space2D, target);
            else VerifyQueryLifetime(_space3D, target);
        }

        private void VerifyQueryLifetime<TPosition>(CollisionSpace<TPosition> space, Target target)
        {
            var manager = space.QueryManager;
            var mouse = CreateMouse(space, U.Vector3.zero);
            Assert.That(manager.TryFind("mouse", out var query), Is.True);
            Assert.That(query, Is.SameAs(mouse.Query));
            var selector = new SharedRaySelector<TPosition>(query);
            using (var selection = new SelectionSystem.SelectionSystem())
            {
                mouse.Update();
                selection.Select(selector.Select());
                Assert.That(selection.Selections, Is.EqualTo(new[] { target.Collider }));
            }
            Assert.That(query.IsDisposed, Is.False);
            space.Dispose();
            Assert.That(query.IsDisposed, Is.True);
            Assert.That(manager.Queries, Is.Empty);
            Assert.That(selector.Hit, Is.Null);
        }

        [TestCase(false), TestCase(true)]
        public void ASharedQueryTracksMovingTargetsAndPreservesIndependentCycles(bool twoD)
        {
            var near = Create(twoD, 0f, 4f);
            var far = Create(twoD, 3f);
            if (twoD) VerifySharedQuery(_space2D, near, far);
            else
            {
                Create(twoD, 100f);
                Create(twoD, -20f);
                VerifySharedQuery(_space3D, near, far);
            }
        }

        // In 2D both targets share the point, so the one created first comes first as the nearest does in 3D.
        private void VerifySharedQuery<TPosition>(CollisionSpace<TPosition> space, Target near, Target far)
        {
            var mouse = CreateMouse(space, U.Vector3.zero);
            var query = mouse.Query;
            var click = new SharedRaySelector<TPosition>(query);
            var focus = new SharedRaySelector<TPosition>(query);
            mouse.Update();
            Assert.That(query.Hits.Count, Is.EqualTo(1));
            Assert.That(focus.Select()[0], Is.SameAs(far.Collider));
            near.Source.transform.position = U.Vector3.zero;
            U.Physics.SyncTransforms();
            U.Physics2D.SyncTransforms();
            Assert.That(click.Select()[0], Is.SameAs(far.Collider));
            mouse.Update();
            Assert.That(query.Hits.Count, Is.EqualTo(2));
            if (typeof(TPosition) == typeof(N.Vector3))
                Assert.That(query.Hits[0].Distance, Is.LessThan(query.Hits[1].Distance));
            else Assert.That(query.Hits[0].Distance, Is.EqualTo(query.Hits[1].Distance));
            Assert.That(click.Select()[0], Is.SameAs(near.Collider));
            mouse.Update();
            Assert.That(focus.Select()[0], Is.SameAs(near.Collider));
            Assert.That(click.SelectNext()[0], Is.SameAs(far.Collider));
            click.Select();

            // A camera that moves under a resting pointer shows another place.
            _camera.transform.position += U.Vector3.right * 0.5f;
            mouse.Update();
            Assert.That(query.Hits.Count, Is.EqualTo(2));
            Assert.That(click.SelectNext()[0], Is.SameAs(near.Collider));
            mouse.ScreenPosition = -N.Vector2.One;
            mouse.Update();
            Assert.That(query.Hits, Is.Empty);
            mouse.ScreenPosition = Point(U.Vector3.zero);
            mouse.Update();
            Assert.That(query.Hits.Count, Is.EqualTo(2));

            // Only the conversion needs the camera; the query stays in the space with its last condition.
            U.Object.DestroyImmediate(_camera.gameObject);
            Assert.Throws<ObjectDisposedException>(mouse.Update);
            space.QueryManager.Update();
            Assert.That(focus.Select()[0], Is.SameAs(near.Collider));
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
            var world = twoD ? new U.Vector3(1.5f, 0f, 0f) : U.Vector3.zero;
            var ray = Ray(twoD, world);
            var rectangle = Rectangle(twoD);
            rectangle.Start = Point(new U.Vector3(-3f, -3f, 0f));
            rectangle.End = Point(new U.Vector3(3f, 3f, 0f));
            Assert.That(ray.Select(), Is.Empty);
            Assert.That(rectangle.Select(), Is.Empty);

            if (twoD) VerifyNoHit(_space2D, world);
            else VerifyNoHit(_space3D, world);

            var target = Create(twoD, z: 3f, x: twoD ? 1.5f : 0f);
            Assert.That(ray.Select(), Is.EqualTo(new[] { target.Collider }));
            Assert.That(rectangle.Select(), Is.EqualTo(new[] { target.Collider }));
        }

        private void VerifyNoHit<TPosition>(CollisionSpace<TPosition> space, U.Vector3 world)
        {
            var mouse = CreateMouse(space, world);
            mouse.Update();
            Assert.That(mouse.Query.Enabled, Is.True);
            Assert.That(mouse.Query.Hits, Is.Empty);
        }

        [Test]
        public void ScreenPositionsIn2DIgnoreTheDepthOfTargets()
        {
            _camera.orthographic = false;
            var target = Create(true, 8f, 3f);
            var mouse = CreateMouse(_space2D, new U.Vector3(3.9f, 0f, 0f));
            var rectangle = Rectangle(true);

            void Verify(bool found)
            {
                mouse.Update();
                rectangle.Start = mouse.ScreenPosition - N.Vector2.One;
                rectangle.End = mouse.ScreenPosition + N.Vector2.One;
                Assert.That(mouse.Query.Hits.Count, Is.EqualTo(found ? 1 : 0));
                Assert.That(rectangle.Select(), Is.EqualTo(found ? new[] { target.Collider } : new ColliderHandle[0]));
            }

            // Clicking and dragging agree on the place the collider has in the space.
            Verify(true);
            Assert.That(mouse.Query.Hits[0].Point.X, Is.EqualTo(3.9f).Within(0.001f));

            // The place where the camera draws an object at that depth is empty in the space.
            mouse.ScreenPosition = Point(new U.Vector3(3f, 0f, 8f));
            Verify(false);
        }

        [Test]
        public void ScreenPositionsIn2DFindNothingWhenTheCameraDoesNotSeeThePlane()
        {
            Create(true);
            var mouse = CreateMouse(_space2D, U.Vector3.zero);
            int Count()
            {
                mouse.Update();
                return mouse.Query.Hits.Count;
            }

            Assert.That(Count(), Is.EqualTo(1));
            _camera.farClipPlane = 5f;
            Assert.That(Count(), Is.Zero);
            _camera.farClipPlane = 50f;
            _camera.transform.position = new U.Vector3(0f, 0f, 10f);
            Assert.That(Count(), Is.Zero);
            _camera.transform.SetPositionAndRotation(U.Vector3.back * 10f, U.Quaternion.Euler(0f, 90f, 0f));
            Assert.That(Count(), Is.Zero);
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
            rect.Selector.Layers = 1U << 4;
            rect.Selector.Masks = 1U << 2;
            Assert.That(rect.Select(), Is.EqualTo(new[] { second.Collider }));
        }

        [Test]
        public void Ray2DReturnsTheNativePointForAnIndependentSnapCollider()
        {
            var colliderObject = _space2D.UnityAgency().CreateUnityCollider<U.BoxCollider2D>();
            using var snap = new SnapHandle<N.Vector2>(_space2D, new object(),
                point => new N.Vector2(point.X, 1f));
            snap.Connect(colliderObject);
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
            Assert.That(colliderObject.IsValid, Is.True);
            Assert.That(colliderObject.Handle, Is.Null);
            colliderObject.Dispose();
        }

        [Test]
        public void Ray3DReturnsTheNativePointForAnIndependentSnapCollider()
        {
            var colliderObject = _space3D.UnityAgency().CreateUnityCollider<U.BoxCollider>();
            using var snap = new SnapHandle<N.Vector3>(_space3D, new object(),
                point => new N.Vector3(point.X, 1f, point.Z));
            snap.Connect(colliderObject);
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
            Assert.That(colliderObject.IsValid, Is.True);
            Assert.That(colliderObject.Handle, Is.Null);
            colliderObject.Dispose();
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
            Assert.That(rect.Selector, Is.Not.InstanceOf<IRaySelector>());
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
            var point = Point(U.Vector3.zero);
            Assert.That(ray.Select(), Is.EqualTo(new[] { first.Collider }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { second.Collider }));
            _camera.transform.position += U.Vector3.back;
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { first.Collider }));
            MoveRay(ray, point + N.Vector2.One);
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { first.Collider }));
            MoveRay(ray, new N.Vector2(-100f, -100f));
            Assert.That(ray.SelectNext(), Is.Empty);
        }

        [TestCase(false), TestCase(true)]
        public void DisabledAndInactiveTargetsAreExcludedAndDepthCountsOnlyIn3D(bool twoD)
        {
            var valid = Create(twoD);
            var inactive = Create(twoD, 3f);
            inactive.Source.SetActive(false);
            var behind = Create(twoD, -20f).Collider;
            var beyond = Create(twoD, 100f).Collider;
            var others = twoD ? new[] { behind, beyond } : new ColliderHandle[0];
            Assert.That(Rectangle(twoD).Select(),
                Is.EquivalentTo(new List<ColliderHandle>(others) { valid.Collider }));
            if (twoD) ((ColliderHandle2D)valid.Collider).Enabled = false;
            else ((ColliderHandle3D)valid.Collider).Enabled = false;
            Assert.That(Rectangle(twoD).Select(), Is.EquivalentTo(others));
        }

        [Test]
        public void RectanglesIn2DFollowTheShapeAndNeedNoArea()
        {
            var turned = _space2D.CreateBoxCollider(new object(), N.Vector2.One * 2f,
                new Transform2D(N.Vector2.Zero, 45f));
            var other = _space2D.CreateBoxCollider(new object(), N.Vector2.One,
                new Transform2D(new N.Vector2(4f, 0f), 0f));
            U.Physics2D.SyncTransforms();
            var rectangle = new RectangularSelector2D(_space2D)
            {
                Start = new N.Vector2(1.1f, 1.1f), End = new N.Vector2(1.3f, 1.3f),
            };
            Assert.That(rectangle.Select(), Is.Empty);
            rectangle.Start = N.Vector2.One * 0.5f;
            Assert.That(rectangle.Select(), Is.EqualTo(new[] { turned }));
            rectangle.Start = new N.Vector2(-3f, 0f);
            rectangle.End = new N.Vector2(5f, 0f);
            Assert.That(rectangle.Select(), Is.EquivalentTo(new[] { turned, other }));
            rectangle.Start = rectangle.End = new N.Vector2(4f, 0f);
            Assert.That(rectangle.Select(), Is.EqualTo(new[] { other }));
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
                var box = Space2D().CreateBoxCollider(new object(), N.Vector2.One * 3f);
                outsider = box.Source().gameObject;
            }
            else
            {
                var box = Space3D().CreateBoxCollider(new object(), N.Vector3.One * 3f);
                outsider = box.Source().gameObject;
            }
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
        public void DestroyedCameraRejectsSelectionOnTheScreen(bool twoD)
        {
            var target = Create(twoD);
            var ray = Ray(twoD);
            var rectangle = Rectangle(twoD);
            rectangle.Select();
            U.Object.DestroyImmediate(_camera.gameObject);
            Assert.Throws<ObjectDisposedException>(() => ray.Select());

            // The 2D rectangle is already in the space, so it needs the camera no more.
            if (twoD) Assert.That(rectangle.Selector.Select(), Is.EqualTo(new[] { target.Collider }));
            else Assert.Throws<ObjectDisposedException>(() => rectangle.Select());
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
