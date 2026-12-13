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
        private sealed class ConfiguredAgency : CollisionAgency<Vector2>, ICollisionSpaceInitializer<Vector2>
        {
            public CollisionSpace<Vector2> Attempt { get; private set; }

            public ConfiguredAgency(CollisionAgencyBindings<Vector2> bindings) : base(bindings) { }

            public void InitializeSpace(CollisionSpace<Vector2> space)
            {
                var first = Attempt == null;
                Attempt = space;
                space.SetBounds(new SpatialBounds<Vector2>(Vector2.Zero, Vector2.One));
                if (first) throw new InvalidOperationException("Rejected initial settings.");
            }
        }

        [Test]
        public void FailedInitializationReleasesOnlyTheAttemptAndAllowsRetry()
        {
            var subscriptions = 0;
            using var agency = new ConfiguredAgency(new CollisionAgencyBindings<Vector2>(() => true,
                (_, _, _, _) => Array.Empty<AgencyRaycastHit<Vector2>>(),
                _ => { subscriptions++; return () => subscriptions--; }, _ => { }));

            Assert.Throws<InvalidOperationException>(() => new CollisionSpace<Vector2>(agency));
            Assert.That(agency.Attempt.IsDisposed, Is.True);
            Assert.That(agency.Attempt.HasBounds, Is.False);
            Assert.That(agency.IsValid, Is.True);
            Assert.That(subscriptions, Is.Zero);

            using var space = new CollisionSpace<Vector2>(agency);
            Assert.That(agency.Attempt, Is.SameAs(space));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            Assert.Throws<InvalidOperationException>(() => new CollisionSpace<Vector2>(agency));
            Assert.That(subscriptions, Is.EqualTo(1));
            agency.Dispose();
            Assert.That(space.IsDisposed, Is.True);
            Assert.That(subscriptions, Is.Zero);
        }

        [Test]
        public void TwoDimensionalConsumersUseThePositionContract() =>
            Verify(new Vector2(3f, 0.2f), new Vector2(3f, 1f), Vector2.UnitY);

        [Test]
        public void ThreeDimensionalConsumersUseThePositionContract() =>
            Verify(new Vector3(3f, 0.2f, 0f), new Vector3(3f, 1f, 0f), Vector3.UnitY);

        private static void Verify<P>(P position, P desired, P normal)
        {
            Action<AgencyCollisionNotification<P>> notify = null;
            var hits = new List<AgencyRaycastHit<P>>();
            var bindings = new CollisionAgencyBindings<P>(() => true,
                (_, _, _, _) => hits,
                callback => { notify = callback; return () => notify = null; }, _ => { });
            using var space = new CollisionSpace<P>(new CollisionAgency<P>(bindings));
            ICollisionAgency<P> agency = space.Agency;
            var enabled = new SpatialProperty<bool>(() => true, _ => { });
            var trigger = new SpatialProperty<bool>(() => false, _ => { });
            var source = new ColliderBindings(enabled, trigger, () => true, (_, _) => { });
            IColliderObject<P> colliderObject = new ColliderObject<P>(agency, source);
            using var snap = new SnapHandle<P>(space, colliderObject, new object(), point =>
            {
                Assert.That(point, Is.EqualTo(position));
                return desired;
            });
            var otherObject = new ColliderObject<P>(agency, source);
            var other = space.BindCollider(otherObject, new object());
            using var selection = new Selection();
            selection.Select(new[] { snap });
            hits.Add(new AgencyRaycastHit<P>(colliderObject, position, normal, 1f));

            var hit = space.RaycastAll(position, normal)[0];
            Assert.That(hit.Collider, Is.SameAs(snap));
            Assert.That(((ISnapHandle<P>)hit.Collider).GetDesiredPoint(hit.Point), Is.EqualTo(desired));
            Assert.That(snap.Collisions, Is.Empty);
            Assert.That(other.Collisions, Is.Empty);
            Assert.That(agency.ColliderObjects, Is.EquivalentTo(new[] { colliderObject, otherObject }));
            Assert.That(snap.ColliderObject, Is.SameAs(colliderObject));
            Assert.That(colliderObject.Handle, Is.SameAs(snap));
            Assert.That(other.ColliderObject, Is.SameAs(otherObject));
            Assert.That(otherObject.Handle, Is.SameAs(other));
            Assert.That(typeof(IColliderHandle<P>).GetProperty(nameof(snap.ColliderObject)), Is.Null);

            notify(new AgencyCollisionNotification<P>(colliderObject, otherObject, false, CollisionPhase.Enter, 1,
                new[] { new ContactPoint<P>(position, normal, -0.1f) }));
            space.Update(0.02f);
            IColliderHandle<P> readOnly = snap;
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
            Assert.That(agency.ColliderObjects, Is.Empty);
        }
    }
}
