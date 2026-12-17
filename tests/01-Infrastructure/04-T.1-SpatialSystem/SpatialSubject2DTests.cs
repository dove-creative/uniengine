using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Infrastructure;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class SpatialSubject2DTests
    {
        internal static ColliderHandle2D Create(SpatialFixture2D fixture, object subject,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue,
            bool trigger = false)
        {
            var state = new SpatialFixture2D.ColliderState();
            state.Trigger.Value = trigger;
            return (ColliderHandle2D)fixture.Space.BindCollider(new ColliderObject2D(fixture.Agency,
                fixture.Bindings(state)),
                subject, callbacks, layers, masks);
        }

        internal static void Send(SpatialFixture2D fixture, ColliderHandle2D self, ColliderHandle2D other,
            CollisionPhase phase, long id, bool trigger = false, IReadOnlyList<ContactPoint<Vector2>> points = null) =>
            fixture.Notify(new CollisionNotification<Vector2>(new CollisionPair<Vector2>(self, other), trigger, phase,
                id, points));

        [TearDown]
        public void TearDown() => ExceptionHandler.SetHandler(null);

        [Test]
        public void SubjectsAggregateContactsAndKeepIndependentIdentity()
        {
            using var fixture = new SpatialFixture2D();
            var events = new List<(string Phase, CollisionInfo<Vector2> Info)>();
            ColliderHandle2D self = null;
            void Record(string phase, CollisionInfo<Vector2> info)
            {
                events.Add((phase, info));
                Assert.That(self.Collisions.Any(item => ReferenceEquals(item.Subject, info.Subject)),
                    Is.EqualTo(phase != "exit"));
            }
            self = Create(fixture, new object(), new ColliderCallbacks<Vector2>(
                collisionEnter: info => Record("enter", info), collisionStay: info => Record("stay", info),
                collisionExit: info => Record("exit", info)));
            var subject = new EqualSubject();
            var a = Create(fixture, subject);
            var b = Create(fixture, subject);
            var c = Create(fixture, new EqualSubject());
            Send(fixture, self, a, CollisionPhase.Enter, 1);
            Send(fixture, self, b, CollisionPhase.Enter, 2);
            Send(fixture, self, c, CollisionPhase.Enter, 3);
            fixture.Space.Update(0.02f);
            Assert.That(events.Select(item => item.Phase), Is.EqualTo(new[] { "enter", "enter" }));
            Assert.That(self.Collisions.Count, Is.EqualTo(2));
            Assert.That(self.Collisions[0].Contacts.Count, Is.EqualTo(2));
            events.Clear();
            Send(fixture, self, a, CollisionPhase.Exit, 1);
            fixture.Space.Update(0.02f);
            Assert.That(events.Select(item => item.Phase), Is.EqualTo(new[] { "stay", "stay" }));
            Assert.That(events[0].Info.Contacts[0].Handle, Is.SameAs(b));
            events.Clear();
            Send(fixture, self, b, CollisionPhase.Exit, 2);
            fixture.Space.Update(0.02f);
            Assert.That(events.Select(item => item.Phase), Is.EqualTo(new[] { "exit", "stay" }));
            Assert.That(events[0].Info.Contacts[0].Handle, Is.SameAs(b));
        }

        [Test]
        public void MixedTypesPointsSnapshotsAndReentryArePreserved()
        {
            using var fixture = new SpatialFixture2D();
            var events = new List<string>();
            var self = Create(fixture, new object(), new ColliderCallbacks<Vector2>(
                collisionEnter: info => { events.Add("enter"); Assert.That(info.Contacts.All(c => !c.IsTrigger)); },
                collisionStay: info => events.Add("stay"), collisionExit: info => events.Add("exit"),
                triggerEnter: info => { events.Add("trigger"); Assert.That(info.ContactPoints, Is.Empty); },
                triggerStay: info => events.Add("trigger stay")));
            var subject = new object();
            var contact = Create(fixture, subject);
            var sensor = Create(fixture, subject, trigger: true);
            var points = new List<ContactPoint<Vector2>> { new(Vector2.One, Vector2.UnitX * 2, -0.25f) };
            Send(fixture, self, contact, CollisionPhase.Enter, 1, points: points);
            points.Clear();
            Send(fixture, self, sensor, CollisionPhase.Enter, 2, true);
            fixture.Space.Update(0.02f);
            Assert.That(events, Is.EqualTo(new[] { "enter", "trigger" }));
            Assert.That(self.Collisions.Single().Contacts.Count, Is.EqualTo(2));
            var snapshot = self.Collisions;
            Assert.That(snapshot[0].ContactPoints.Single().Normal, Is.EqualTo(Vector2.UnitX));
            Assert.That(contact.Collisions.Single().ContactPoints.Single().Normal, Is.EqualTo(-Vector2.UnitX));
            events.Clear();
            Send(fixture, self, contact, CollisionPhase.Stay, 1,
                points: new[] { new ContactPoint<Vector2>(Vector2.Zero, Vector2.UnitY, 0f) });
            fixture.Space.Update(0.02f);
            Assert.That(events, Is.EqualTo(new[] { "stay", "trigger stay" }));
            Assert.That(self.Collisions[0].ContactPoints.Single().Position, Is.EqualTo(Vector2.Zero));
            Assert.That(snapshot[0].ContactPoints.Single().Position, Is.EqualTo(Vector2.One));
            fixture.Space.Update(0.02f);
            Assert.That(self.Collisions[0].ContactPoints.Single().Normal, Is.EqualTo(Vector2.UnitY));
            events.Clear();
            Send(fixture, self, contact, CollisionPhase.Exit, 1);
            Send(fixture, self, contact, CollisionPhase.Enter, 3);
            fixture.Space.Update(0.02f);
            Assert.That(events, Is.EqualTo(new[] { "exit", "enter", "trigger stay" }));
            Assert.That(self.Collisions[0].Contacts.Count, Is.EqualTo(2), "Empty points do not end contact.");
        }

        [Test]
        public void StayUpdatesBothSidesBeforeAnyCallbackAndWithoutAStayCallback()
        {
            using var fixture = new SpatialFixture2D();
            ColliderHandle2D other = null;
            var observed = new List<Vector2>();
            var self = Create(fixture, new object(), new ColliderCallbacks<Vector2>(collisionStay: info =>
            {
                observed.Add(info.ContactPoints.Single().Position);
                observed.Add(other.Collisions.Single().ContactPoints.Single().Position);
            }));
            other = Create(fixture, new object());
            Send(fixture, self, other, CollisionPhase.Enter, 1,
                points: new[] { new ContactPoint<Vector2>(Vector2.Zero, Vector2.UnitY, 0f) });
            fixture.Space.Update(0.02f);
            var snapshot = other.Collisions;

            // The stay names the pair in the opposite order, so its normals point toward the other collider.
            Send(fixture, other, self, CollisionPhase.Stay, 1,
                points: new[] { new ContactPoint<Vector2>(Vector2.One, Vector2.UnitX, 0f) });
            fixture.Space.Update(0.02f);
            Assert.That(observed, Is.EqualTo(new[] { Vector2.One, Vector2.One }));
            Assert.That(other.Collisions.Single().ContactPoints.Single().Normal, Is.EqualTo(Vector2.UnitX));
            Assert.That(self.Collisions.Single().ContactPoints.Single().Normal, Is.EqualTo(-Vector2.UnitX));
            Assert.That(snapshot.Single().ContactPoints.Single().Position, Is.EqualTo(Vector2.Zero));
        }

        [Test]
        public void FiltersViewsAndQueriesUseLogicalBitsAfterUpdate()
        {
            using var fixture = new SpatialFixture2D();
            var enters = 0;
            var exits = 0;
            var self = Create(fixture, new object(), new ColliderCallbacks<Vector2>(
                collisionEnter: _ => enters++, collisionExit: _ => exits++), 1U, 2U | 4U);
            var subject = new object();
            var a = Create(fixture, subject, layers: 2U, masks: 1U);
            var b = Create(fixture, subject, layers: 4U, masks: 1U | 8U);
            Send(fixture, self, a, CollisionPhase.Enter, 1,
                points: new[] { new ContactPoint<Vector2>(Vector2.Zero, Vector2.UnitX, 0) });
            Send(fixture, self, b, CollisionPhase.Enter, 2);
            fixture.Space.Update(0.02f);
            var view = self.Filtered(uint.MaxValue, 2U);
            var snapshot = view.Collisions;
            Assert.That(snapshot.Single().Contacts.Single().Handle, Is.SameAs(a));
            Assert.That(snapshot.Single().ContactPoints.Count, Is.EqualTo(1));
            fixture.Overlaps.AddRange(new[] { a, b });
            Assert.That(fixture.Space.OverlapCircle(Vector2.Zero, 1f, new SpatialQueryFilter(4U)),
                Is.EqualTo(new[] { b }));
            a.Masks = 0;
            Assert.That(view.Collisions.Single().Contacts.Count, Is.EqualTo(1));
            fixture.Space.Update(0.02f);
            Assert.That(view.Collisions, Is.Empty);
            Assert.That(snapshot.Single().Contacts.Single().Handle, Is.SameAs(a));
            Assert.That(exits, Is.Zero);
            b.Masks = 0;
            fixture.Space.Update(0.02f);
            Assert.That(exits, Is.EqualTo(1));
            a.Masks = 1U;
            fixture.Space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1), "Allowing requires a new engine observation.");
            Send(fixture, self, a, CollisionPhase.Enter, 3);
            fixture.Space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(2));
            self.Dispose();
            Assert.That(view.IsValid, Is.False);
            Assert.Throws<ObjectDisposedException>(() => _ = view.Collisions);
        }

        [Test]
        public void ColliderKeepsExactlyOneLayer()
        {
            using var fixture = new SpatialFixture2D();
            foreach (var layers in new[] { 0U, 3U, uint.MaxValue })
            {
                Assert.Throws<ArgumentOutOfRangeException>(
                    () => fixture.Space.CreateCircleCollider(new object(), 1f, layers: layers));
                Assert.Throws<ArgumentOutOfRangeException>(() => fixture.First.Layers = layers);
            }

            Assert.That(fixture.First.Layers, Is.EqualTo(1U), "A rejected value must leave the layer alone.");
            fixture.First.Layers = 1U << 31;
            fixture.Space.Update(0.02f);
            Assert.That(fixture.First.Layers, Is.EqualTo(1U << 31));
            Assert.That(fixture.FirstState.Layers.Value, Is.EqualTo(1U << 31));
        }

        [Test]
        public void LayerKeptByTheObjectIsReadUnlessOneIsGiven()
        {
            using var fixture = new SpatialFixture2D();
            var state = new SpatialFixture2D.ColliderState();
            state.Layers.Value = 1U << 4;
            var handle = fixture.Space.BindCollider(new LayeredObject(fixture, state), new object(), masks: 2U);
            Assert.That(handle.Layers, Is.EqualTo(1U << 4));
            fixture.Space.Update(0.02f);
            Assert.That(state.Layers.Value, Is.EqualTo(1U << 4));

            state.Layers.Value = 1U << 5;
            handle.Masks = 4U;
            fixture.Space.Update(0.02f);
            Assert.That((state.Layers.Value, handle.Layers), Is.EqualTo((1U << 5, 1U << 5)),
                "Changing only the masks must not write an older layer.");

            handle.Layers = 1U << 6;
            fixture.Space.Update(0.02f);
            Assert.That((state.Layers.Value, handle.Layers), Is.EqualTo((1U << 6, 1U << 6)));

            var given = new SpatialFixture2D.ColliderState();
            given.Layers.Value = 1U << 4;
            var other = fixture.Space.BindCollider(new LayeredObject(fixture, given), new object(), layers: 1U << 8);
            Assert.That(other.Layers, Is.EqualTo(1U << 8));
            fixture.Space.Update(0.02f);
            Assert.That(given.Layers.Value, Is.EqualTo(1U << 8));
        }

        // Stands for an engine object that has a layer of its own, such as a Unity GameObject.
        private class LayeredObject : ColliderObject2D, IColliderObject<Vector2>
        {
            public uint? Layers => _state.Layers.Value;
            private readonly SpatialFixture2D.ColliderState _state;


            public LayeredObject(SpatialFixture2D fixture, SpatialFixture2D.ColliderState state)
                : base(fixture.Agency, fixture.Bindings(state)) => _state = state;
        }

        [Test]
        public void SharedSelfSubjectDoesNotCombineCallbacksAndDisposalIsOnce()
        {
            using var fixture = new SpatialFixture2D();
            var subject = new object();
            var calls = 0;
            var disposed = 0;
            var callbacks = new ColliderCallbacks<Vector2>(collisionEnter: _ => calls++, disposed: () => disposed++);
            var a = Create(fixture, subject, callbacks);
            var b = Create(fixture, subject, callbacks);
            Send(fixture, a, fixture.First, CollisionPhase.Enter, 1);
            Send(fixture, b, fixture.First, CollisionPhase.Enter, 2);
            fixture.Space.Update(0.02f);
            Assert.That(calls, Is.EqualTo(2));
            a.ColliderObject.Dispose();
            a.Dispose();
            Assert.That(disposed, Is.EqualTo(1));
            Assert.That(fixture.First.Collisions.Single().Contacts.Single().Handle, Is.SameAs(b));
            Assert.That(typeof(ColliderHandle2D).GetEvents(), Is.Empty);
        }

        [Test]
        public void FailedSubjectCallbackExcludesOnlyItsActualContacts()
        {
            using var fixture = new SpatialFixture2D();
            var errors = new List<Exception>();
            ExceptionHandler.SetHandler(errors.Add);
            var self = Create(fixture, new object(), new ColliderCallbacks<Vector2>(
                collisionStay: _ => throw new ApplicationException("group")));
            var subject = new object();
            var a = Create(fixture, subject);
            var b = Create(fixture, subject);
            var trigger = Create(fixture, subject, trigger: true);
            Send(fixture, self, a, CollisionPhase.Enter, 1);
            Send(fixture, self, b, CollisionPhase.Enter, 2);
            Send(fixture, self, trigger, CollisionPhase.Enter, 3, true);
            fixture.Space.Update(0.02f);
            fixture.Space.Update(0.02f);
            Assert.That(errors.Count, Is.EqualTo(1));
            Assert.That(self.IsDisposed && a.IsDisposed && b.IsDisposed, Is.True);
            Assert.That(trigger.IsValid && fixture.First.IsValid, Is.True);
            Assert.That(trigger.Collisions, Is.Empty);
        }

        [Test]
        public void DisposeInsideCallbackPreventsFurtherDelivery()
        {
            using var fixture = new SpatialFixture2D();
            ColliderHandle2D self = null;
            var released = 0;
            var calls = 0;
            self = Create(fixture, new object(), new ColliderCallbacks<Vector2>(
                collisionEnter: _ => { calls++; self.Dispose(); }, disposed: () => released++));
            Send(fixture, self, fixture.First, CollisionPhase.Enter, 1);
            Send(fixture, self, fixture.Second, CollisionPhase.Enter, 2);
            fixture.Space.Update(0.02f);
            self.Dispose();
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(released, Is.EqualTo(1));
            Assert.That(fixture.First.Collisions, Is.Empty);
        }

        [Test]
        public void InterruptedFilterUpdateDoesNotReviveAnOldQueuedStart()
        {
            using var fixture = new SpatialFixture2D();
            var enters = 0;
            var self = Create(fixture, new object(), new ColliderCallbacks<Vector2>(collisionEnter: _ => enters++));
            Send(fixture, self, fixture.First, CollisionPhase.Enter, 1);
            self.Masks = 0U;
            fixture.OnUpdate = _ => throw new ApplicationException("interrupted");
            Assert.Throws<ApplicationException>(() => fixture.Space.Update(0.02f));
            fixture.OnUpdate = null;
            self.Masks = uint.MaxValue;
            fixture.Space.Update(0.02f);
            Assert.That(enters, Is.Zero);
            Send(fixture, self, fixture.First, CollisionPhase.Enter, 2);
            fixture.Space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
        }

        private sealed class EqualSubject
        {
            public override bool Equals(object obj) => obj is EqualSubject;
            public override int GetHashCode() => 1;
        }
    }
}
