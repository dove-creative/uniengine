using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class RayManagerTests
    {
        [Test]
        public void EachActiveInstanceQueriesOnceAndPublishesAnIndependentSnapshot()
        {
            using var world = new SpatialFixture2D();
            var manager = world.Space.RayManager;
            using var ray = new Ray<Vector2>(Vector2.Zero, Vector2.UnitX * 3, 12, new SpatialQueryFilter(1, false));
            using var other = new Ray<Vector2>(ray.Origin, ray.Direction, ray.MaxDistance, ray.Filter);
            manager.Register(ray);
            manager.Register(other);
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
        public void OnlyTheOwnerCanDisposeAndRegistrationIsExclusive()
        {
            using var world = new SpatialFixture2D();
            using var another = new SpatialFixture2D();
            var first = world.Space.RayManager;
            var second = another.Space.RayManager;
            using var unsupported = new Pointer<Vector2>(_ => null);
            Assert.That(world.Space.SupportsScreenRays, Is.False);
            Assert.Throws<NotSupportedException>(() => first.Register(unsupported));
            Assert.That(unsupported.Manager, Is.Null);
            using var ray = new Ray<Vector2>(Vector2.One, Vector2.UnitX);
            first.Register(ray);
            Assert.Throws<InvalidOperationException>(() => first.Register(ray));
            Assert.Throws<InvalidOperationException>(() => second.Register(ray));
            Assert.That(second.Unregister(ray), Is.False);
            world.Hits.Add(new(world.First, Vector2.One, Vector2.UnitY, 5));
            first.Update();
            Assert.That(first.Unregister(ray), Is.True);
            Assert.That(ray.Hits, Is.Empty);
            first.Register(ray);
            first.Update();
            world.Space.Dispose();
            Assert.That(first.Queries, Is.Empty);
            Assert.That(ray.Manager, Is.Null);
            Assert.That(ray.Hits, Is.Empty);
            Assert.That(ray.IsDisposed, Is.False);
            Assert.Throws<ObjectDisposedException>(() => first.Register(ray));
            Assert.Throws<ObjectDisposedException>(first.Update);
            second.Register(ray);
            ray.Dispose();
            ray.Dispose();
            Assert.That(second.Queries, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => second.Register(ray));
            Assert.Throws<ObjectDisposedException>(() => ray.Enabled = true);
        }

        [Test]
        public void OnlySpatialQueryImplementationsCanRegister()
        {
            using var world = new SpatialFixture3D();
            var manager = world.Space.RayManager;
            var foreign = new ForeignPointer();
            Assert.Throws<ArgumentNullException>(() => manager.Register(null));
            Assert.Throws<ArgumentException>(() => manager.Register(foreign));
            Assert.Throws<ArgumentException>(() => manager.Unregister(foreign));
            using var pointer = new Pointer<Vector3>(_ => null);
            Assert.Throws<ArgumentOutOfRangeException>(() => pointer.ScreenPosition = new Vector2(float.NaN, 0));
            manager.Register(pointer);
            Assert.That(manager.Queries, Is.EqualTo(new ISpatialQuery<Vector3>[] { pointer }));
        }

        private class ForeignPointer : IPointer<Vector3>
        {
            public bool Enabled { get; set; }
            public SpatialQueryFilter Filter { get; set; }
            public Vector2 ScreenPosition { get; set; }
            public IReadOnlyList<SpatialRaycastHit<Vector3>> Hits => Array.Empty<SpatialRaycastHit<Vector3>>();
            public void Dispose() { }
        }

        [Test]
        public void ProjectionFailureAndReentrancyDoNotLeavePreviousHits()
        {
            using var world = new SpatialFixture3D();
            var manager = world.Space.RayManager;
            world.Hits.Add(new(world.First, Vector3.One, Vector3.UnitY, 5));
            Action callback = null;
            using var ray = new Pointer<Vector3>(_ =>
            {
                callback?.Invoke();
                return new ScreenRayProjection(Vector3.Zero, Vector3.UnitZ);
            });
            using var other = new Ray<Vector3>(Vector3.Zero, Vector3.UnitZ);
            manager.Register(other);
            manager.Register(ray);
            manager.Update();
            Assert.That(ray.Hits.Count, Is.EqualTo(1));
            callback = manager.Update;
            Assert.Throws<InvalidOperationException>(manager.Update);
            Assert.That(ray.Hits, Is.Empty);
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
            callback = () => manager.Unregister(ray);
            manager.Update();
            Assert.That(other.Hits.Count, Is.EqualTo(1));
            Assert.That(ray.Hits, Is.Empty);
            Assert.That(ray.Manager, Is.Null);
        }
    }
}
