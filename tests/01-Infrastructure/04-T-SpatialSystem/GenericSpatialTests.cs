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
            IColliderComponent<P> component = new ColliderComponent<P>(agency, source);
            using var snap = new SnapHandle<P>(space, component, new object(), point =>
            {
                Assert.That(point, Is.EqualTo(position));
                return desired;
            });
            var otherComponent = new ColliderComponent<P>(agency, source);
            var other = space.BindCollider(otherComponent, new object());
            using var selection = new Selection();
            selection.Select(new[] { snap });
            hits.Add(new AgencyRaycastHit<P>(component, position, normal, 1f));

            var hit = space.RaycastAll(position, normal)[0];
            Assert.That(hit.Collider, Is.SameAs(snap));
            Assert.That(((ISnapHandle<P>)hit.Collider).GetDesiredPoint(hit.Point), Is.EqualTo(desired));
            Assert.That(snap.Collisions, Is.Empty);
            Assert.That(other.Collisions, Is.Empty);
            Assert.That(agency.Components.Count, Is.EqualTo(2));

            notify(new AgencyCollisionNotification<P>(component, otherComponent, false, CollisionPhase.Enter, 1,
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
            Assert.That(agency.Components, Is.Empty);
        }
    }
}
