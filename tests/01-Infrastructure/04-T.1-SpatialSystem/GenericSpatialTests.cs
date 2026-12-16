using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;
using Selection = BlackThunder.UniEngine.SelectionSystem.SelectionSystem;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class GenericSpatialTests
    {
        private sealed class RequestingAgency : CollisionAgency<Vector2>
        {
            public SpatialBoundsRequest<Vector2>? Request;
            public override SpatialBoundsRequest<Vector2>? RequestedBounds => Request;

            public RequestingAgency(CollisionAgencyBindings<Vector2> bindings) : base(bindings) { }

            public void Change(SpatialBoundsRequest<Vector2>? request)
            {
                Request = request;
                NotifyRequestedBoundsChanged();
            }
        }

        private static CollisionAgencyBindings<Vector2> Bindings(Action subscribe, Action unsubscribe) =>
            new(() => true, (_, _, _, _) => Array.Empty<AgencyRaycastHit<Vector2>>(),
                (_, _) => Array.Empty<IColliderObject<Vector2>>(),
                _ => { subscribe(); return unsubscribe; }, _ => { });

        [Test]
        public void ConnectingReadsTheRequestedBoundsAndFollowsChanges()
        {
            var subscriptions = 0;
            var disconnected = 0;
            using var agency = new RequestingAgency(Bindings(() => subscriptions++, () => subscriptions--));
            agency.Request = new SpatialBoundsRequest<Vector2>(SpatialBoundsMode.Logical,
                new SpatialBounds<Vector2>(Vector2.Zero, Vector2.One));
            using var space = new CollisionSpace<Vector2>();
            space.Disconnected += () => disconnected++;
            Assert.That(space.IsConnected, Is.False);
            Assert.That(space.HasBounds, Is.False);
            Assert.That(agency.Space, Is.Null);
            Assert.Throws<ArgumentNullException>(() => agency.Connect(null));

            space.Connect(agency);
            Assert.That(space.IsConnected, Is.True);
            Assert.That(space.Agency, Is.SameAs(agency));
            Assert.That(agency.Space, Is.SameAs(space));
            Assert.That(agency.Space.Bounds, Is.EqualTo(agency.Request.Value.Bounds));
            Assert.That(agency.Space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            Assert.That(subscriptions, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => space.Connect(agency));
            using (var other = new CollisionSpace<Vector2>())
            {
                Assert.Throws<InvalidOperationException>(() => other.Connect(agency));
                Assert.That(other.IsConnected, Is.False);
            }
            Assert.That(subscriptions, Is.EqualTo(1));

            agency.Change(null);
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            agency.Change(new SpatialBoundsRequest<Vector2>(SpatialBoundsMode.None));
            Assert.That(space.HasBounds, Is.False);
            Assert.That(agency.Space.Bounds, Is.Null);
            Assert.That(agency.Space.BoundsMode, Is.EqualTo(SpatialBoundsMode.None));

            agency.Dispose();
            Assert.That(agency.Space, Is.Null);
            Assert.That(space.IsDisposed, Is.False);
            Assert.That(space.IsConnected, Is.False);
            Assert.That(space.Agency, Is.Null);
            Assert.That(disconnected, Is.EqualTo(1));
            Assert.That(subscriptions, Is.Zero);
            Assert.That(space.RaycastAll(Vector2.Zero, Vector2.UnitX), Is.Empty);
            space.Update(0.02f);
            Assert.Throws<InvalidOperationException>(() => space.Connect(agency));
        }

        [Test]
        public void FailedConnectionLeavesTheSpaceUnconnectedAndAllowsRetry()
        {
            var subscriptions = 0;
            var reject = true;
            using var agency = new RequestingAgency(Bindings(() =>
            {
                if (reject) throw new InvalidOperationException("Rejected subscription.");
                subscriptions++;
            }, () => subscriptions--));
            using var space = new CollisionSpace<Vector2>();

            Assert.Throws<InvalidOperationException>(() => space.Connect(agency));
            Assert.That(space.IsConnected, Is.False);
            Assert.That(space.Agency, Is.Null);
            Assert.That(agency.Space, Is.Null);
            Assert.That(subscriptions, Is.Zero);

            reject = false;
            space.Connect(agency);
            Assert.That(space.IsConnected, Is.True);
            Assert.That(agency.Space, Is.SameAs(space));
            Assert.That(subscriptions, Is.EqualTo(1));
            space.Dispose();
            Assert.That(agency.IsValid, Is.True);
            Assert.That(agency.Space, Is.Null);
            Assert.That(subscriptions, Is.Zero);
        }

        [Test]
        public void AnUnconnectedSpaceFindsNothing()
        {
            using var space = new CollisionSpace<Vector3>();
            var pointer = new Pointer<Vector3>(space.QueryManager, "point");
            space.QueryManager.Update();
            Assert.That(pointer.Hits, Is.Empty);
            Assert.That(space.OverlapPoint(Vector3.Zero), Is.Empty);
            Assert.Throws<ArgumentOutOfRangeException>(() => space.OverlapPoint(new Vector3(float.NaN)));
            space.Dispose();
            Assert.Throws<ObjectDisposedException>(() => space.OverlapPoint(Vector3.Zero));
        }

        [Test]
        public void TwoDimensionalConsumersUseThePositionContract() =>
            Verify(new Vector2(3f, 0.2f), new Vector2(3f, 1f), Vector2.UnitY);

        [Test]
        public void ThreeDimensionalConsumersUseThePositionContract() =>
            Verify(new Vector3(3f, 0.2f, 0f), new Vector3(3f, 1f, 0f), Vector3.UnitY);

        private static void Verify<TPosition>(TPosition position, TPosition desired, TPosition normal)
        {
            Action<AgencyCollisionNotification<TPosition>> notify = null;
            var hits = new List<AgencyRaycastHit<TPosition>>();
            var overlaps = new List<IColliderObject<TPosition>>();
            var bindings = new CollisionAgencyBindings<TPosition>(() => true,
                (_, _, _, _) => hits,
                (_, _) => overlaps,
                callback => { notify = callback; return () => notify = null; }, _ => { });
            using var collisionAgency = new CollisionAgency<TPosition>(bindings);
            ICollisionAgency<TPosition> agency = collisionAgency;
            using var space = new CollisionSpace<TPosition>();
            space.Connect(agency);
            var enabled = new SpatialProperty<bool>(() => true, _ => { });
            var trigger = new SpatialProperty<bool>(() => false, _ => { });
            var source = new ColliderBindings(enabled, trigger, () => true, (_, _) => { });
            IColliderObject<TPosition> colliderObject = new ColliderObject<TPosition>(agency, source);
            using var snap = new SnapHandle<TPosition>(space, new object(), point =>
            {
                Assert.That(point, Is.EqualTo(position));
                return desired;
            });
            Assert.That(colliderObject.Handle, Is.Null);
            Assert.Throws<ArgumentNullException>(() => colliderObject.Connect(null));
            snap.Connect(colliderObject);
            Assert.That(colliderObject.Handle, Is.SameAs(snap));
            var otherObject = new ColliderObject<TPosition>(agency, source);
            var other = space.BindCollider(otherObject, new object());
            using var selection = new Selection();
            selection.Select(new[] { snap });
            hits.Add(new AgencyRaycastHit<TPosition>(colliderObject, position, normal, 1f));

            var hit = space.RaycastAll(position, normal)[0];
            Assert.That(hit.Collider, Is.SameAs(snap));
            Assert.That(((ISnapHandle<TPosition>)hit.Collider).GetDesiredPoint(hit.Point), Is.EqualTo(desired));

            // A point means the same in both dimensions: what contains it, with no surface and no distance.
            overlaps.AddRange(new[] { otherObject, colliderObject });
            Assert.That(space.OverlapPoint(position), Is.EqualTo(new[] { snap, other }));
            var pointer = new Pointer<TPosition>(space.QueryManager, "point", position);
            space.QueryManager.Update();
            Assert.That(pointer.Hits.Count, Is.EqualTo(2));
            hit = pointer.Hits[0];
            Assert.That(hit.Collider, Is.SameAs(snap));
            Assert.That((hit.Point, hit.Normal, hit.Distance), Is.EqualTo((position, default(TPosition), 0f)));
            Assert.That(snap.Collisions, Is.Empty);
            Assert.That(other.Collisions, Is.Empty);
            Assert.That(agency.ColliderObjects, Is.EquivalentTo(new[] { colliderObject, otherObject }));
            Assert.That(snap.ColliderObject, Is.SameAs(colliderObject));
            Assert.That(space.FindCollider(colliderObject), Is.SameAs(snap));
            Assert.That(other.ColliderObject, Is.SameAs(otherObject));
            Assert.That(space.FindCollider(otherObject), Is.SameAs(other));
            Assert.That(typeof(IColliderHandle<TPosition>).GetProperty(nameof(snap.ColliderObject)), Is.Null);

            notify(new AgencyCollisionNotification<TPosition>(colliderObject, otherObject, false, CollisionPhase.Enter,
                1, new[] { new ContactPoint<TPosition>(position, normal, -0.1f) }));
            space.Update(0.02f);
            IColliderHandle<TPosition> readOnly = snap;
            var contact = readOnly.Collisions[0].Contacts[0];
            Assert.That(contact.Handle, Is.SameAs(other));
            Assert.That(contact.ContactPoints[0].Position, Is.EqualTo(position));
            var snapshot = readOnly.Collisions;
            var view = snap.Filtered();
            Assert.That(view.Collisions[0].ContactPoints[0].Position, Is.EqualTo(position));
            Assert.That(view, Is.Not.InstanceOf<IDisposable>());

            space.RaycastAll(position, normal);
            Assert.That(snap.Collisions, Is.SameAs(snapshot));
            space.Dispose();
            Assert.That(selection.Selections, Is.Empty);
            Assert.That(view.IsValid, Is.False);
            Assert.That(snapshot[0].Contacts.Count, Is.EqualTo(1));
            Assert.That(agency.ColliderObjects, Is.EquivalentTo(new[] { colliderObject, otherObject }));
            Assert.That(colliderObject.Handle, Is.Null);
            Assert.That(otherObject.Handle, Is.Null);
            Assert.That(colliderObject.IsValid, Is.True);
        }
    }
}
