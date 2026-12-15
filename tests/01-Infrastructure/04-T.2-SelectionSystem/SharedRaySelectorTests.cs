using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;
using Selection = BlackThunder.UniEngine.SelectionSystem.SelectionSystem;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SelectionSystem")]
    public class SharedRaySelectorTests
    {
        [Test]
        public void FocusAndCyclingShareOneQueryWithIndependentFilters()
        {
            using var world = new SpatialFixture2D();
            using var selection = new Selection();
            var ray = selection.CreateRay(world.Space, Vector2.Zero, Vector2.UnitX);
            var focus = new SharedRaySelector<Vector2>(ray) { Masks = 2 };
            var click = new SharedRaySelector<Vector2>(ray);
            var snap = new SnapHandle<Vector2>(world.Space, new object(), p => new(p.X, 1));
            snap.Connect(new ColliderObject2D(world.Agency, world.Bindings(new SpatialFixture2D.ColliderState())));
            world.Second.Layers = 2;
            world.Second.Masks = 1;
            world.Space.Update(0.02f);
            world.Hits.Add(new(snap, Vector2.One, Vector2.UnitY, 5));
            world.Hits.Add(new(world.Second, Vector2.One, Vector2.UnitY, 6));
            world.Hits.Add(new(snap, new Vector2(2, 0), Vector2.UnitY, 2));
            Assert.That(click.Select(), Is.Empty);
            world.Space.RayManager.Update();
            Assert.That(click.Select()[0], Is.SameAs(snap));
            Assert.That(snap.GetDesiredPoint(click.Hit.Value.Point), Is.EqualTo(new Vector2(2, 1)));
            Assert.That(focus.Select()[0], Is.SameAs(world.Second));
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            focus.Layers = 4;
            Assert.That(focus.Select(), Is.Empty);
            Assert.That(click.SelectNext()[0], Is.SameAs(snap));
            Assert.That(world.QueryCount, Is.EqualTo(1));
            world.Space.RayManager.Update();
            Assert.That(click.Hit, Is.Null);
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            world.Second.Dispose();
            Assert.That(click.Hit, Is.Null);
            Assert.That(click.SelectNext()[0], Is.SameAs(snap));
            Assert.That(world.QueryCount, Is.EqualTo(2));
        }

        [Test]
        public void ProjectionChangesRestartCyclingAndOutsidePositionsClearResults()
        {
            using var world = new SpatialFixture3D();
            using var selection = new Selection();
            world.Hits.Add(new(world.First, Vector3.Zero, Vector3.UnitY, 1));
            world.Hits.Add(new(world.Second, Vector3.One, Vector3.UnitY, 2));
            var view = 1;
            var ray = selection.CreatePointer(world.Space, p => p.X < 0 ? null :
                new ScreenRayProjection(Vector3.Zero, Vector3.UnitZ, 10, view));
            var click = new SharedRaySelector<Vector3>(ray);
            var manager = world.Space.RayManager;
            manager.Update();
            Assert.That(click.Select()[0], Is.SameAs(world.First));
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            click.Select();
            view++;
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.First));
            ray.ScreenPosition = Vector2.One;
            Assert.That(click.Hit, Is.Null);
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.First));
            ray.ScreenPosition = -Vector2.One;
            manager.Update();
            Assert.That(click.Select(), Is.Empty);
            Assert.That(world.QueryCount, Is.EqualTo(4));
        }

        [Test]
        public void SelectionDisposesOnlyItsOwnRays()
        {
            using var world = new SpatialFixture2D();
            using var selection = new Selection();
            using var external = new Ray<Vector2>(Vector2.One, Vector2.UnitX);
            world.Space.RayManager.Register(external);
            var first = selection.CreateRay(world.Space, Vector2.Zero, Vector2.UnitY);
            var second = selection.CreateRay(world.Space, Vector2.Zero, Vector2.UnitY);
            Assert.That(selection.ReleaseQuery(external), Is.False);
            Assert.That(selection.ReleaseQuery(first), Is.True);
            Assert.That(selection.ReleaseQuery(first), Is.False);
            Assert.Throws<ObjectDisposedException>(() => first.Enabled = false);
            selection.Dispose();
            Assert.Throws<ObjectDisposedException>(() => second.Enabled = false);
            Assert.That(world.Space.RayManager.Queries, Is.EqualTo(new[] { external }));
            Assert.Throws<ObjectDisposedException>(() => selection.CreateRay(world.Space, Vector2.One, Vector2.UnitX));
        }

        [Test]
        public void RegisteredQueriesAreOwnedLikeCreatedOnes()
        {
            using var world = new SpatialFixture3D();
            var selection = new Selection();
            var pointer = new Pointer<Vector3>(_ => new ScreenRayProjection(Vector3.Zero, Vector3.UnitZ));
            Assert.Throws<ArgumentNullException>(() => selection.RegisterQuery(null, pointer));
            Assert.Throws<ArgumentNullException>(() => selection.RegisterQuery<Vector3>(world.Space, null));
            selection.RegisterQuery(world.Space, pointer);
            Assert.That(world.Space.RayManager.Queries, Is.EqualTo(new ISpatialQuery<Vector3>[] { pointer }));
            Assert.Throws<InvalidOperationException>(() => selection.RegisterQuery(world.Space, pointer));
            using var external = new Ray<Vector3>(Vector3.Zero, Vector3.UnitZ);
            world.Space.RayManager.Register(external);
            Assert.Throws<InvalidOperationException>(() => selection.RegisterQuery(world.Space, external));
            Assert.That(selection.ReleaseQuery(external), Is.False);
            selection.Dispose();
            Assert.That(pointer.IsDisposed, Is.True);
            Assert.That(external.IsDisposed, Is.False);
            Assert.Throws<ObjectDisposedException>(() => selection.RegisterQuery(world.Space, external));
        }

        [Test]
        public void FailedRegistrationDoesNotClaimOwnership()
        {
            using var world = new SpatialFixture2D();
            using var first = new Selection();
            using var second = new Selection();
            using var ray = new Ray<Vector2>(Vector2.Zero, Vector2.UnitX);
            var manager = world.Space.RayManager;
            manager.Register(ray);
            Assert.Throws<InvalidOperationException>(() => first.RegisterQuery(world.Space, ray));
            manager.Unregister(ray);
            second.RegisterQuery(world.Space, ray);
            first.Dispose();
            Assert.That(ray.IsDisposed, Is.False);
            Assert.That(second.ReleaseQuery(ray), Is.True);
            Assert.That(ray.IsDisposed, Is.True);
        }

        [TestCase(false, false), TestCase(false, true), TestCase(true, false), TestCase(true, true)]
        public void DetachedQueryKeepsItsOnlyOwner(bool usePointer, bool disposeSpace)
        {
            using var original = new SpatialFixture3D();
            using var next = new SpatialFixture3D();
            using var owner = new Selection();
            using var other = new Selection();
            ISpatialQuery<Vector3> query = usePointer
                ? owner.CreatePointer(original.Space, _ => new ScreenRayProjection(Vector3.Zero, Vector3.UnitZ))
                : owner.CreateRay(original.Space, Vector3.Zero, Vector3.UnitZ);
            if (disposeSpace) original.Space.Dispose();
            else original.Space.RayManager.Unregister(query);

            var manager = next.Space.RayManager;
            Assert.Throws<InvalidOperationException>(() => other.RegisterQuery(next.Space, query));
            Assert.Throws<InvalidOperationException>(() => owner.RegisterQuery(next.Space, query));
            Assert.That(manager.Queries, Is.Empty);
            Assert.That(other.ReleaseQuery(query), Is.False);

            // Reconnecting a query to a space does not transfer ownership.
            manager.Register(query);
            other.Dispose();
            manager.Update();
            Assert.That(next.QueryCount, Is.EqualTo(1));
            Assert.That(owner.ReleaseQuery(query), Is.True);
            Assert.That(manager.Queries, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => manager.Register(query));
        }

        [Test]
        public void SharedSelectorsAcceptOnlySpatialQueries()
        {
            Assert.Throws<ArgumentNullException>(() => new SharedRaySelector<Vector2>((IRay<Vector2>)null));
            Assert.Throws<ArgumentException>(() => new SharedRaySelector<Vector2>(new ForeignRay()));
            using var pointer = new Pointer<Vector2>(_ => null);
            Assert.That(new SharedRaySelector<Vector2>(pointer).Query, Is.SameAs(pointer));
        }

        private class ForeignRay : IRay<Vector2>
        {
            public bool Enabled { get; set; }
            public SpatialQueryFilter Filter { get; set; }
            public Vector2 Origin { get; set; }
            public Vector2 Direction { get; set; }
            public float MaxDistance { get; set; }
            public IReadOnlyList<SpatialRaycastHit<Vector2>> Hits => Array.Empty<SpatialRaycastHit<Vector2>>();
            public void Dispose() { }
        }
    }
}
