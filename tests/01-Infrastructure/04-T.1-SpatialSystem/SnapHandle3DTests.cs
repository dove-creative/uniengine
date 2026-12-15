using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;
using Selection = BlackThunder.UniEngine.SelectionSystem.SelectionSystem;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem"), NonParallelizable]
    public class SnapHandle3DTests
    {
        private static SnapHandle<Vector3> Snap(SpatialFixture3D world, IColliderObject3D colliderObject,
            object subject, Func<Vector3, Vector3> getDesiredPoint)
        {
            var snap = new SnapHandle<Vector3>(world.Space, subject, getDesiredPoint);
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
            using var world = new SpatialFixture3D();
            var state = new SpatialFixture3D.ColliderState();
            var colliderObject = new ColliderObject3D(world.Agency, world.Bindings(state));
            var subject = new object();
            var observed = Vector3.Zero;
            using var snap = Snap(world, colliderObject, subject, point =>
            {
                observed = point;
                return new Vector3(point.X, 0f, 0f);
            });
            ISnapHandle<Vector3> contract = snap;
            var reference = new Vector3(3f, 4f, 5f);
            Assert.That(contract.GetDesiredPoint(reference), Is.EqualTo(new Vector3(3f, 0f, 0f)));
            Assert.That(observed, Is.EqualTo(reference));
            Assert.That(contract.Subject, Is.SameAs(subject));
            Assert.That(world.Space.FindCollider(colliderObject), Is.SameAs(snap));

            world.Hits.Add(new SpatialRaycastHit<Vector3>(snap, Vector3.Zero, Vector3.UnitY, 1f));
            Assert.That(world.Space.RaycastAll(Vector3.Zero, Vector3.UnitX)[0].Collider, Is.SameAs(snap));
            using var selection = new Selection();
            selection.Select(new[] { snap });
            Assert.That(selection.Selections[0], Is.SameAs(snap));
            Assert.That(((ISnapHandle<Vector3>)selection.Selections[0]).GetDesiredPoint(reference),
                Is.EqualTo(new Vector3(3f, 0f, 0f)));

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
            using var world = new SpatialFixture3D();
            var colliderObject = new ColliderObject3D(world.Agency, world.Bindings(world.FirstState));
            using var snap = Snap(world, colliderObject, new object(), point => point);
            world.Notify(new CollisionNotification<Vector3>(
                new CollisionPair<Vector3>(snap, world.Second), false, CollisionPhase.Enter, 1));
            world.Space.Update(0.01f);
            Assert.That(snap.Collisions.Count, Is.EqualTo(1));
            Assert.That(snap.Collisions[0].Subject, Is.SameAs(world.Second.Subject));
            Assert.That(snap.Filtered().Collisions[0].Contacts[0].Handle, Is.SameAs(world.Second));
        }

        [Test]
        public void MissingProviderDoesNotConnectOrDisposeTheColliderObject()
        {
            using var world = new SpatialFixture3D();
            var colliderObject = new ColliderObject3D(world.Agency,
                world.Bindings(new SpatialFixture3D.ColliderState()));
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
            using var world = new SpatialFixture3D();
            var colliderObject = new ColliderObject3D(world.Agency,
                world.Bindings(new SpatialFixture3D.ColliderState()));
            var calls = 0;
            using var snap = Snap(world, colliderObject, new object(),
                point => { calls++; return point; });
            Assert.Throws<ArgumentOutOfRangeException>(() => snap.GetDesiredPoint(new Vector3(value)));
            Assert.That(calls, Is.Zero);
            Assert.That(snap.IsValid, Is.True);
        }

        [TestCase(false), TestCase(true)]
        public void FailedProviderDisposesOnlyItsColliderAndRemovesSelections(bool invalidResult)
        {
            using var world = new SpatialFixture3D();
            var colliderObject = new ColliderObject3D(world.Agency,
                world.Bindings(new SpatialFixture3D.ColliderState()));
            using var snap = Snap(world, colliderObject, new object(), point =>
                invalidResult ? new Vector3(float.NaN) : throw new InvalidOperationException("provider"));
            using var selection = new Selection();
            selection.Select(new[] { snap });
            Assert.Catch<Exception>(() => snap.GetDesiredPoint(Vector3.Zero));
            Assert.That(snap.IsDisposed, Is.True);
            Assert.That(selection.Selections, Is.Empty);
            Assert.That(world.First.IsValid && world.Second.IsValid && world.Space.IsValid, Is.True);
        }

        [Test]
        public void DisposingInsideTheProviderDoesNotReturnAStalePoint()
        {
            using var world = new SpatialFixture3D();
            var colliderObject = new ColliderObject3D(world.Agency,
                world.Bindings(new SpatialFixture3D.ColliderState()));
            SnapHandle<Vector3> snap = null;
            snap = Snap(world, colliderObject, new object(), point =>
            {
                snap.Dispose();
                return point;
            });
            Assert.Throws<ObjectDisposedException>(() => snap.GetDesiredPoint(Vector3.Zero));
            Assert.That(snap.IsDisposed, Is.True);
        }
    }
}
