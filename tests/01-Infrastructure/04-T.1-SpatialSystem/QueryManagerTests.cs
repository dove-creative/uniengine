using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class QueryManagerTests
    {
        [Test]
        public void EachActiveInstanceQueriesOnceAndPublishesAnIndependentSnapshot()
        {
            using var world = new SpatialFixture2D();
            var manager = world.Space.QueryManager;
            var ray = new Ray<Vector2>(manager, "ray", Vector2.Zero, Vector2.UnitX * 3, 12,
                new SpatialQueryFilter(1, false));
            var other = new Ray<Vector2>(manager, "other", ray.Origin, ray.Direction, ray.MaxDistance, ray.Filter);
            world.Hits.Add(new(world.First, Vector2.One, Vector2.UnitY, 5));
            world.Hits.Add(new(world.Second, Vector2.Zero, Vector2.UnitY, 1));
            world.Space.Update(0.02f);
            Assert.That(world.QueryCount, Is.Zero);
            manager.Update();
            Assert.That(world.QueryCount, Is.EqualTo(2));
            Assert.That(world.UpdateCount, Is.EqualTo(1));
            Assert.That(world.LastDirection, Is.EqualTo(Vector2.UnitX));
            Assert.That(world.LastFilter.IncludeTriggers, Is.False);
            var snapshot = ray.Hits;
            Assert.That(snapshot[0].Collider, Is.SameAs(world.Second));
            Assert.Throws<NotSupportedException>(() => ((IList<SpatialRaycastHit<Vector2>>)snapshot).Clear());
            other.Enabled = false;
            Assert.That(other.Hits, Is.Empty);
            world.Hits.RemoveAt(1);
            manager.Update();
            Assert.That(world.QueryCount, Is.EqualTo(3));
            Assert.That(ray.Hits[0].Collider, Is.SameAs(world.First));
            Assert.That(snapshot.Count, Is.EqualTo(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => ray.Direction = Vector2.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => ray.Origin = new Vector2(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => ray.MaxDistance = -1);
            Assert.That(ray.Hits.Count, Is.EqualTo(1));
            ray.Filter = new SpatialQueryFilter(2);
            Assert.That(ray.Hits, Is.Empty);
            manager.Update();
            Assert.That(ray.Hits, Is.Empty);
            Assert.That(world.Space.RaycastAll(ray.Origin, ray.Direction).Count, Is.EqualTo(1));
            Assert.That(world.QueryCount, Is.EqualTo(5));
        }

        [Test]
        public void QueriesAreFoundByAUniqueNameInTheirSpace()
        {
            using var world = new SpatialFixture2D();
            using var another = new SpatialFixture2D();
            var manager = world.Space.QueryManager;
            var ray = new Ray<Vector2>(manager, "aim", Vector2.Zero, Vector2.UnitX);
            var pointer = new Pointer<Vector2>(manager, "mouse");
            Assert.That(manager.Queries.Keys, Is.EquivalentTo(new[] { "aim", "mouse" }));
            Assert.That(manager.Queries["aim"], Is.SameAs(ray));
            Assert.That(manager.Queries["mouse"], Is.SameAs(pointer));
            Assert.That(manager.TryFind("aim", out var found), Is.True);
            Assert.That(found, Is.SameAs(ray));
            Assert.That(found.Manager, Is.SameAs(manager));
            Assert.That(manager.TryFind("Aim", out _), Is.False);

            Assert.Throws<InvalidOperationException>(() => new Pointer<Vector2>(manager, "aim"));
            Assert.That(manager.Queries.Count, Is.EqualTo(2));
            var elsewhere = new Ray<Vector2>(another.Space.QueryManager, "aim", Vector2.Zero, Vector2.UnitX);
            Assert.That(another.Space.QueryManager.Queries["aim"], Is.SameAs(elsewhere));

            ray.Dispose();
            Assert.That(manager.TryFind("aim", out _), Is.False);
            var replacement = new Ray<Vector2>(manager, "aim", Vector2.Zero, Vector2.UnitX);
            ray.Dispose();
            Assert.That(manager.TryFind("aim", out found), Is.True);
            Assert.That(found, Is.SameAs(replacement));
        }

        [Test]
        public void InvalidArgumentsLeaveNoQueryBehind()
        {
            using var world = new SpatialFixture2D();
            var manager = world.Space.QueryManager;
            Assert.Throws<ArgumentNullException>(() => new Ray<Vector2>(null, "aim", Vector2.Zero, Vector2.UnitX));
            Assert.Throws<ArgumentNullException>(() => new Ray<Vector2>(manager, null, Vector2.Zero, Vector2.UnitX));
            Assert.Throws<ArgumentException>(() => new Ray<Vector2>(manager, " ", Vector2.Zero, Vector2.UnitX));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new Ray<Vector2>(manager, "aim", Vector2.Zero, Vector2.Zero));
            Assert.Throws<ArgumentNullException>(() => new Pointer<Vector2>(null, "aim"));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new Pointer<Vector2>(manager, "aim", new Vector2(float.NaN, 0)));
            Assert.That(manager.Queries, Is.Empty);

            var pointer = new Pointer<Vector2>(manager, "aim", Vector2.One);
            Assert.Throws<ArgumentOutOfRangeException>(() => pointer.Position = new Vector2(float.NaN, 0));
            Assert.That(pointer.Position, Is.EqualTo(Vector2.One));
        }

        [Test]
        public void SpaceDisposesItsQueries()
        {
            using var world = new SpatialFixture2D();
            var manager = world.Space.QueryManager;
            var ray = new Ray<Vector2>(manager, "aim", Vector2.One, Vector2.UnitX);
            var released = new Ray<Vector2>(manager, "released", Vector2.One, Vector2.UnitX);
            world.Hits.Add(new(world.First, Vector2.One, Vector2.UnitY, 5));
            manager.Update();
            Assert.That(ray.Hits.Count, Is.EqualTo(1));

            released.Dispose();
            released.Dispose();
            Assert.That(released.Hits, Is.Empty);
            Assert.That(manager.Queries.Values, Is.EqualTo(new[] { ray }));
            Assert.Throws<ObjectDisposedException>(() => released.Enabled = false);

            world.Space.Dispose();
            Assert.That(ray.IsDisposed, Is.True);
            Assert.That(ray.Hits, Is.Empty);
            Assert.That(manager.Queries, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => ray.Origin = Vector2.Zero);
            Assert.Throws<ObjectDisposedException>(manager.Update);
            Assert.Throws<ObjectDisposedException>(
                () => new Ray<Vector2>(manager, "late", Vector2.One, Vector2.UnitX));
        }

        [Test]
        public void PointerFindsCollidersAtThePointInCreationOrder()
        {
            using var world = new SpatialFixture2D();
            var manager = world.Space.QueryManager;
            var pointer = new Pointer<Vector2>(manager, "mouse", new Vector2(2, 4));

            // More hits than the small arrays that an unstable sort happens to keep in order.
            var handles = new List<ColliderHandle2D> { world.First, world.Second };
            for (var i = 0; i < 40; i++)
                handles.Add(world.Create(world.Bindings(new SpatialFixture2D.ColliderState())));
            world.Overlaps.AddRange(Enumerable.Reverse(handles));
            manager.Update();
            Assert.That(world.LastPoint, Is.EqualTo(new Vector2(2, 4)));
            Assert.That(pointer.Hits.Select(hit => hit.Collider), Is.EqualTo(handles));
            Assert.That(pointer.Hits.All(hit => hit.Point == new Vector2(2, 4) && hit.Distance == 0f), Is.True);
            Assert.That(world.Space.OverlapPoint(Vector2.One), Is.EqualTo(handles));

            // Results belong to the position they were found at.
            var snapshot = pointer.Hits;
            Assert.Throws<NotSupportedException>(() => ((IList<SpatialRaycastHit<Vector2>>)snapshot).Clear());
            pointer.Position = new Vector2(2, 4);
            Assert.That(pointer.Hits, Is.SameAs(snapshot));
            pointer.Position = Vector2.Zero;
            Assert.That(pointer.Hits, Is.Empty);
            Assert.That(snapshot.Count, Is.EqualTo(handles.Count));

            var queries = world.QueryCount;
            pointer.Enabled = false;
            manager.Update();
            Assert.That(pointer.Hits, Is.Empty);
            Assert.That(world.QueryCount, Is.EqualTo(queries));
        }

        [Test]
        public void OverlappingCollidersAreFoundFromTheSmallestZ()
        {
            using var world = new SpatialFixture2D();
            var manager = world.Space.QueryManager;
            var pointer = new Pointer<Vector2>(manager, "mouse");
            var third = world.Create(world.Bindings(new SpatialFixture2D.ColliderState()));
            world.Overlaps.AddRange(new[] { world.First, world.Second, third });
            world.First.Z = 5f;
            world.Second.Z = -1.5f;
            Assert.That(third.Z, Is.Zero);

            // Layers only filter, so their bits do not change the order.
            world.Second.Layers = 2U;
            third.Layers = 4U;
            world.Space.Update(0.02f);
            manager.Update();
            var expected = new[] { world.Second, third, world.First };
            Assert.That(pointer.Hits.Select(hit => hit.Collider), Is.EqualTo(expected));
            Assert.That(world.Space.OverlapPoint(Vector2.Zero), Is.EqualTo(expected));
            pointer.Filter = new SpatialQueryFilter(1U | 2U);
            manager.Update();
            Assert.That(pointer.Hits.Select(hit => hit.Collider), Is.EqualTo(new[] { world.Second, world.First }));

            // The next query follows a change without an update of the space; the same Z keeps the creation order.
            world.First.Z = world.Second.Z;
            Assert.That(pointer.Hits[0].Collider, Is.SameAs(world.Second));
            manager.Update();
            Assert.That(pointer.Hits.Select(hit => hit.Collider), Is.EqualTo(new[] { world.First, world.Second }));
        }

        [Test]
        public void ZOnlyOrdersRayHitsAtTheSameDistance()
        {
            using var world = new SpatialFixture2D();
            var far = world.Create(world.Bindings(new SpatialFixture2D.ColliderState()));
            far.Z = -10f;
            world.First.Z = 1f;
            world.Second.Z = -1f;

            // A handle without a Z of its own counts as zero.
            var snap = new SnapHandle<Vector2>(world.Space, new object(), point => point);
            snap.Connect(new ColliderObject2D(world.Agency, world.Bindings(new SpatialFixture2D.ColliderState())));
            world.Hits.Add(new(far, Vector2.One, Vector2.UnitY, 5));
            world.Hits.Add(new(world.First, Vector2.Zero, Vector2.UnitY, 0));
            world.Hits.Add(new(snap, Vector2.Zero, Vector2.UnitY, 0));
            world.Hits.Add(new(world.Second, Vector2.Zero, Vector2.UnitY, 0));
            var hits = world.Space.RaycastAll(Vector2.Zero, Vector2.UnitX);
            Assert.That(hits.Select(hit => hit.Collider),
                Is.EqualTo(new ColliderHandle<Vector2>[] { world.Second, snap, world.First, far }));
        }

        [Test]
        public void ZIsAFiniteValueKeptOnlyByTheHandle()
        {
            using var world = new SpatialFixture2D();
            var handle = new ColliderHandle2D(world.Space, new object()) { Z = 2f };
            Assert.Throws<ArgumentOutOfRangeException>(() => handle.Z = float.NaN);
            Assert.Throws<ArgumentOutOfRangeException>(() => handle.Z = float.PositiveInfinity);
            Assert.That(handle.Z, Is.EqualTo(2f));
            handle.Dispose();
            Assert.Throws<ObjectDisposedException>(() => handle.Z = 1f);
            Assert.Throws<ObjectDisposedException>(() => { _ = handle.Z; });

            var pose = world.First.Pose;
            world.First.Z = 3f;
            world.Space.Update(0.02f);
            Assert.That(world.First.Pose, Is.EqualTo(pose));

            world.Space.SetBounds(new SpatialBounds<Vector2>(-Vector2.One, Vector2.One), SpatialBoundsMode.Physical);
            var wall = (ColliderHandle2D)world.Agency.ColliderObjects.Select(world.Space.FindCollider)
                .First(collider => ReferenceEquals(collider?.Subject, world.Space));
            Assert.Throws<InvalidOperationException>(() => wall.Z = 1f);
        }

        [Test]
        public void QueryFailureAndReentrancyDoNotLeavePreviousHits()
        {
            using var world = new SpatialFixture3D();
            var manager = world.Space.QueryManager;
            world.Hits.Add(new(world.First, Vector3.One, Vector3.UnitY, 5));
            world.Overlaps.Add(world.First);
            Action callback = null;
            var running = 0;
            var other = new Ray<Vector3>(manager, "other", Vector3.Zero, Vector3.UnitZ);
            var pointer = new Pointer<Vector3>(manager, "mouse");

            // The pointer runs second, so the callback interrupts an update that already has a result.
            world.OnQuery = () => { if (++running % 2 == 0) callback?.Invoke(); };
            manager.Update();
            Assert.That(pointer.Hits.Count, Is.EqualTo(1));
            callback = manager.Update;
            Assert.Throws<InvalidOperationException>(manager.Update);
            Assert.That(running, Is.EqualTo(4));
            Assert.That(pointer.Hits, Is.Empty);
            Assert.That(other.Hits, Is.Empty);
            callback = () => world.Space.Update(0.02f);
            Assert.Throws<InvalidOperationException>(manager.Update);
            var rejected = false;
            world.OnUpdate = _ =>
            {
                try { manager.Update(); }
                catch (InvalidOperationException) { rejected = true; }
            };
            world.Space.Update(0.02f);
            Assert.That(rejected, Is.True);

            callback = () => pointer.Enabled = false;
            manager.Update();
            Assert.That(pointer.Hits, Is.Empty);
            Assert.That(other.Hits.Count, Is.EqualTo(1));
            pointer.Enabled = true;

            Ray<Vector3> added = null;
            callback = () =>
            {
                pointer.Dispose();
                added = new Ray<Vector3>(manager, "mouse", Vector3.Zero, Vector3.UnitZ);
            };
            manager.Update();
            Assert.That(other.Hits.Count, Is.EqualTo(1));
            Assert.That(pointer.Hits, Is.Empty);
            Assert.That(added.Hits, Is.Empty);
            callback = null;
            manager.Update();
            Assert.That(added.Hits.Count, Is.EqualTo(1));
        }
    }
}
