using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SelectionSystem")]
    public class RayHitTests
    {
        private class Ray : RaySelector<Vector2>
        {
            public List<SpatialRaycastHit<Vector2>> Hits { get; } = new();
            public bool Fail { get; set; }
            protected override IEnumerable<SpatialRaycastHit<Vector2>> FindHits() =>
                Fail ? throw new InvalidOperationException("query") : Hits;
        }


        [Test]
        public void SelectedHitKeepsTheNearestPointAndCanBeUsedForSnapping()
        {
            using var world = new SpatialFixture2D();
            var colliderObject = new ColliderObject2D(world.Agency,
                world.Bindings(new SpatialFixture2D.ColliderState()));
            using var snap = new SnapHandle<Vector2>(world.Space, new object(), p => new(p.X, 1f));
            snap.Connect(colliderObject);
            var ray = new Ray();
            ray.Hits.Add(new SpatialRaycastHit<Vector2>(snap, new(9f, 0.8f), Vector2.UnitY, 9f));
            ray.Hits.Add(new SpatialRaycastHit<Vector2>(world.First, Vector2.Zero, Vector2.UnitY, 4f));
            ray.Hits.Add(new SpatialRaycastHit<Vector2>(snap, new(3f, 0.2f), Vector2.UnitY, 2f));

            Assert.That(ray.Select()[0], Is.SameAs(snap));
            var hit = ((IRaySelector<Vector2>)ray).Hit.Value;
            Assert.That(snap.GetDesiredPoint(hit.Point), Is.EqualTo(new Vector2(3f, 1f)));
            Assert.That(ray.SelectNext()[0], Is.SameAs(world.First));
            Assert.That(ray.Hit.Value.Collider, Is.SameAs(world.First));
            Assert.That(ray.SelectNext()[0], Is.SameAs(snap));
            Assert.That(hit.Point, Is.EqualTo(new Vector2(3f, 0.2f)));
            Assert.That(snap.Collisions, Is.Empty);
        }

        [Test]
        public void MissingDisposedAndFailedQueriesClearTheHit()
        {
            using var world = new SpatialFixture2D();
            var ray = new Ray();
            ray.Hits.Add(new SpatialRaycastHit<Vector2>(world.First, Vector2.Zero, Vector2.UnitY, 1f));
            ray.Select();
            Assert.That(ray.Hit.HasValue, Is.True);
            ray.Fail = true;
            Assert.Throws<InvalidOperationException>(() => ray.Select());
            Assert.That(ray.Hit, Is.Null);
            ray.Fail = false;
            ray.Select();
            world.First.Dispose();
            Assert.That(ray.SelectNext(), Is.Empty);
            Assert.That(ray.Hit, Is.Null);
            ray.Hits.Clear();
            Assert.That(ray.Select(), Is.Empty);
            Assert.That(ray.Hit, Is.Null);
        }
    }
}
