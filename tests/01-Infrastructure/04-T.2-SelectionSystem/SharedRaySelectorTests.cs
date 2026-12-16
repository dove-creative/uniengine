using System;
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
            var manager = world.Space.QueryManager;
            var ray = new Ray<Vector2>(manager, "aim", Vector2.Zero, Vector2.UnitX);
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
            manager.Update();
            Assert.That(click.Select()[0], Is.SameAs(snap));
            Assert.That(snap.GetDesiredPoint(click.Hit.Value.Point), Is.EqualTo(new Vector2(2, 1)));
            Assert.That(focus.Select()[0], Is.SameAs(world.Second));
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            focus.Layers = 4;
            Assert.That(focus.Select(), Is.Empty);
            Assert.That(click.SelectNext()[0], Is.SameAs(snap));
            Assert.That(world.QueryCount, Is.EqualTo(1));
            manager.Update();
            Assert.That(click.Hit, Is.Null);
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            world.Second.Dispose();
            Assert.That(click.Hit, Is.Null);
            Assert.That(click.SelectNext()[0], Is.SameAs(snap));
            Assert.That(world.QueryCount, Is.EqualTo(2));
        }

        [Test]
        public void ChangedRaysRestartCyclingAndDisabledOnesClearResults()
        {
            using var world = new SpatialFixture3D();
            world.Hits.Add(new(world.First, Vector3.Zero, Vector3.UnitY, 1));
            world.Hits.Add(new(world.Second, Vector3.One, Vector3.UnitY, 2));
            var manager = world.Space.QueryManager;
            var ray = new Ray<Vector3>(manager, "mouse", Vector3.Zero, Vector3.UnitZ, 10);
            var click = new SharedRaySelector<Vector3>(ray);
            manager.Update();
            Assert.That(click.Select()[0], Is.SameAs(world.First));
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            click.Select();
            ray.Origin = Vector3.UnitX;
            Assert.That(click.Hit, Is.Null);
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.First));

            // Writing the same values every tick keeps the order.
            ray.Origin = Vector3.UnitX;
            ray.Direction = Vector3.UnitZ;
            ray.Enabled = true;
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            ray.Enabled = false;
            manager.Update();
            Assert.That(click.Select(), Is.Empty);
            ray.Enabled = true;
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.First));
            Assert.That(world.QueryCount, Is.EqualTo(5));
        }

        [Test]
        public void AnotherPositionOfAPointerRestartsCycling()
        {
            using var world = new SpatialFixture3D();
            world.Overlaps.AddRange(new[] { world.Second, world.First });
            var manager = world.Space.QueryManager;
            var pointer = new Pointer<Vector3>(manager, "mouse", Vector3.One);
            var click = new SharedRaySelector<Vector3>(pointer);
            manager.Update();
            Assert.That(world.LastPoint, Is.EqualTo(Vector3.One));
            Assert.That(click.Select()[0], Is.SameAs(world.First));
            pointer.Position = Vector3.One;
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            pointer.Position = Vector3.Zero;
            Assert.That(click.Hit, Is.Null);
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.First));
        }

        [Test]
        public void CyclingFollowsTheZOfOverlappingTargets()
        {
            using var world = new SpatialFixture2D();
            world.Overlaps.AddRange(new[] { world.First, world.Second });
            world.Second.Z = -1f;
            var manager = world.Space.QueryManager;
            var click = new SharedRaySelector<Vector2>(new Pointer<Vector2>(manager, "mouse"));
            manager.Update();
            Assert.That(click.Select()[0], Is.SameAs(world.Second));
            Assert.That(click.SelectNext()[0], Is.SameAs(world.First));

            // Another order alone does not restart cycling.
            world.First.Z = -2f;
            manager.Update();
            Assert.That(click.SelectNext()[0], Is.SameAs(world.Second));
            Assert.That(click.Select()[0], Is.SameAs(world.First));
        }

        [Test]
        public void SelectorsOnlyReadTheQueryTheSpaceOwns()
        {
            using var world = new SpatialFixture2D();
            using var selection = new Selection();
            Assert.Throws<ArgumentNullException>(() => new SharedRaySelector<Vector2>(null));
            var manager = world.Space.QueryManager;
            var pointer = new Pointer<Vector2>(manager, "mouse");
            world.Overlaps.Add(world.First);

            // Another consumer needs only the name to select from the same query.
            Assert.That(manager.TryFind("mouse", out var query), Is.True);
            var selector = new SharedRaySelector<Vector2>(query);
            Assert.That(selector.Query, Is.SameAs(pointer));
            manager.Update();
            selection.Select(selector.Select());
            Assert.That(selection.Selections, Is.EqualTo(new[] { world.First }));
            selection.Dispose();
            Assert.That(pointer.IsDisposed, Is.False);
            Assert.That(selector.Hit.HasValue, Is.True);

            pointer.Dispose();
            Assert.That(selector.Hit, Is.Null);
            Assert.That(selector.SelectNext(), Is.Empty);
            world.Space.Dispose();
            Assert.That(world.QueryCount, Is.EqualTo(1));
        }
    }
}
