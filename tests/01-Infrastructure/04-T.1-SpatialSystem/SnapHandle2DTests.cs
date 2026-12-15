using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;
using Selection = BlackThunder.UniEngine.SelectionSystem.SelectionSystem;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem"), NonParallelizable]
    public class SnapHandle2DTests
    {
        private static SnapHandle<Vector2> Snap(SpatialFixture2D world, IColliderObject2D colliderObject,
            object subject, Func<Vector2, Vector2> getDesiredPoint)
        {
            var snap = new SnapHandle<Vector2>(world.Space, subject, getDesiredPoint);
            try { snap.Connect(colliderObject); }
            catch
            {
                snap.Dispose();
                throw;
            }
            return snap;
        }

        [Test]
        public void SnapIsARegisteredColliderAndUsesWorldCoordinates()
        {
            using var world = new SpatialFixture2D();
            var state = new SpatialFixture2D.ColliderState();
            var colliderObject = new ColliderObject2D(world.Agency, world.Bindings(state));
            var subject = new object();
            var observed = Vector2.Zero;
            using var snap = Snap(world, colliderObject, subject, point =>
            {
                observed = point;
                return new Vector2(point.X, 0f);
            });
            ISnapHandle<Vector2> contract = snap;
            var reference = new Vector2(3f, 4f);
            Assert.That(contract.GetDesiredPoint(reference), Is.EqualTo(new Vector2(3f, 0f)));
            Assert.That(observed, Is.EqualTo(reference));
            Assert.That(contract.Subject, Is.SameAs(subject));
            Assert.That(world.Space.FindCollider(colliderObject), Is.SameAs(snap));

            world.Hits.Add(new SpatialRaycastHit<Vector2>(snap, Vector2.Zero, Vector2.UnitY, 1f));
            Assert.That(world.Space.RaycastAll(Vector2.Zero, Vector2.UnitX)[0].Collider, Is.SameAs(snap));
            using var selection = new Selection();
            selection.Select(new[] { snap });
            Assert.That(selection.Selections[0], Is.SameAs(snap));
            Assert.That(((ISnapHandle<Vector2>)selection.Selections[0]).GetDesiredPoint(reference),
                Is.EqualTo(new Vector2(3f, 0f)));

            snap.Dispose();
            Assert.That(colliderObject.IsDisposed, Is.False);
            Assert.That(colliderObject.IsConnected, Is.False);
            Assert.That(state.Releases, Is.Zero);
            Assert.That(selection.Selections, Is.Empty);
            Assert.That(world.Second.IsValid, Is.True);
            Assert.Throws<ObjectDisposedException>(() => contract.GetDesiredPoint(reference));
        }

        [Test]
        public void SnapRetainsCollisionContactsAndFilteredViews()
        {
            using var world = new SpatialFixture2D();
            var colliderObject = new ColliderObject2D(world.Agency, world.Bindings(world.FirstState));
            using var snap = Snap(world, colliderObject, new object(), point => point);
            world.Notify(new CollisionNotification<Vector2>(
                new CollisionPair<Vector2>(snap, world.Second), false, CollisionPhase.Enter, 1));
            world.Space.Update(0.01f);
            Assert.That(snap.Collisions.Count, Is.EqualTo(1));
            Assert.That(snap.Collisions[0].Subject, Is.SameAs(world.Second.Subject));
            Assert.That(snap.Filtered().Collisions[0].Contacts[0].Handle, Is.SameAs(world.Second));
        }

        [Test]
        public void MissingProviderDoesNotConnectOrDisposeTheColliderObject()
        {
            using var world = new SpatialFixture2D();
            var colliderObject = new ColliderObject2D(world.Agency,
                world.Bindings(new SpatialFixture2D.ColliderState()));
            Assert.Throws<ArgumentNullException>(() =>
                Snap(world, colliderObject, new object(), null));
            Assert.That(colliderObject.IsConnected, Is.False);
            Assert.That(colliderObject.IsValid, Is.True);
            using var snap = Snap(world, colliderObject, new object(), point => point);
            Assert.Throws<InvalidOperationException>(() =>
                Snap(world, colliderObject, new object(), point => point));
            Assert.That(snap.IsValid, Is.True);
        }

        [TestCase(float.NaN), TestCase(float.PositiveInfinity)]
        public void InvalidReferencePointsDoNotInvokeTheProvider(float value)
        {
            using var world = new SpatialFixture2D();
            var colliderObject = new ColliderObject2D(world.Agency,
                world.Bindings(new SpatialFixture2D.ColliderState()));
            var calls = 0;
            using var snap = Snap(world, colliderObject, new object(),
                point => { calls++; return point; });
            Assert.Throws<ArgumentOutOfRangeException>(() => snap.GetDesiredPoint(new Vector2(value)));
            Assert.That(calls, Is.Zero);
            Assert.That(snap.IsValid, Is.True);
        }

        [TestCase(false), TestCase(true)]
        public void FailedProviderDisposesOnlyItsColliderAndRemovesSelections(bool invalidResult)
        {
            using var world = new SpatialFixture2D();
            var colliderObject = new ColliderObject2D(world.Agency,
                world.Bindings(new SpatialFixture2D.ColliderState()));
            using var snap = Snap(world, colliderObject, new object(), point =>
                invalidResult ? new Vector2(float.NaN) : throw new InvalidOperationException("provider"));
            using var selection = new Selection();
            selection.Select(new[] { snap });
            Assert.Catch<Exception>(() => snap.GetDesiredPoint(Vector2.Zero));
            Assert.That(snap.IsDisposed, Is.True);
            Assert.That(selection.Selections, Is.Empty);
            Assert.That(world.First.IsValid && world.Second.IsValid && world.Space.IsValid, Is.True);
        }

        [Test]
        public void DisposingInsideTheProviderDoesNotReturnAStalePoint()
        {
            using var world = new SpatialFixture2D();
            var colliderObject = new ColliderObject2D(world.Agency,
                world.Bindings(new SpatialFixture2D.ColliderState()));
            SnapHandle<Vector2> snap = null;
            snap = Snap(world, colliderObject, new object(), point =>
            {
                snap.Dispose();
                return point;
            });
            Assert.Throws<ObjectDisposedException>(() => snap.GetDesiredPoint(Vector2.Zero));
            Assert.That(snap.IsDisposed, Is.True);
        }
    }
}
