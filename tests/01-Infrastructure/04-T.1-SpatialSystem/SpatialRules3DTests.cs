using System.Numerics;
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Infrastructure;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
#if !UNITY_2022_3_OR_NEWER
    [NonParallelizable]
#endif
    public class SpatialRules3DTests
    {
        [SetUp]
        public void SetUp() => ExceptionHandler.SetHandler(null);

        [TearDown]
        public void TearDown() => ExceptionHandler.SetHandler(null);

        [Test]
        public void FinalSettingsApplyAtUpdateAndCallbackChangesWaitForNextUpdate()
        {
            using var fixture = new SpatialFixture3D();
            var events = new List<string>();
            fixture.Space.CollisionEnter += _ =>
            {
                events.Add("enter");
                fixture.First.Enabled = false;
                Assert.That(fixture.FirstState.Enabled.Value, Is.True);
            };
            fixture.Space.CollisionExit += _ => events.Add("exit");
            fixture.First.Enabled = false;
            fixture.First.Enabled = true;
            fixture.OnUpdate = _ => fixture.Send(true);
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter" }));
            Assert.That(fixture.FirstState.Enabled.Value, Is.True);
            fixture.OnUpdate = null;
            fixture.Space.Update(0.1f);
            Assert.That(fixture.FirstState.Enabled.Value, Is.False);
            Assert.That(events, Is.EqualTo(new[] { "enter", "exit" }));
            fixture.Space.Update(0.1f);
            Assert.That(events.Count, Is.EqualTo(2));
            Assert.That(fixture.QueryCount, Is.Zero);
        }

        [Test]
        public void PreviousExitCannotEndNewRelationshipAndReactivationDoesNotInventEnter()
        {
            using var fixture = new SpatialFixture3D();
            var pair = new CollisionPair<Vector3>(fixture.First, fixture.Second);
            var events = new List<string>();
            fixture.Space.CollisionEnter += _ => events.Add("enter");
            fixture.Space.CollisionExit += _ => events.Add("exit");
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Enter, 10));
            Assert.That(events, Is.Empty);
            fixture.Space.Update(0.1f);
            fixture.First.Enabled = false;
            fixture.Space.Update(0.1f);
            fixture.First.Enabled = true;
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter", "exit" }));
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Enter, 20));
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Exit, 10));
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter", "exit", "enter" }));
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Exit, 20));
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Exit, 20));
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Enter, 30));
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter", "exit", "enter", "exit", "enter" }));
        }

        [Test]
        public void TriggerChangesEndOnlyTheChangedKindAndNeedNativeConfirmation()
        {
            using var fixture = new SpatialFixture3D();
            var events = new List<string>();
            fixture.Space.CollisionEnter += _ => events.Add("contact enter");
            fixture.Space.CollisionExit += _ => events.Add("contact exit");
            fixture.Space.TriggerEnter += _ => events.Add("trigger enter");
            fixture.Space.TriggerExit += _ => events.Add("trigger exit");
            fixture.Send(true);
            fixture.Space.Update(0.1f);
            fixture.First.IsTrigger = true;
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "contact enter", "contact exit" }));
            fixture.Send(true, true);
            fixture.Space.Update(0.1f);
            fixture.Second.IsTrigger = true;
            fixture.Space.Update(0.1f);
            fixture.First.IsTrigger = false;
            fixture.Space.Update(0.1f);
            Assert.That(events.Count, Is.EqualTo(3));
            fixture.Second.IsTrigger = false;
            fixture.Space.Update(0.1f);
            Assert.That(events[3], Is.EqualTo("trigger exit"));
        }

        [Test]
        public void NestedNativeDeliveryWaitsUntilBothColliderCallbacksComplete()
        {
            using var fixture = new SpatialFixture3D();
            var order = new List<string>();
            fixture.Space.CollisionEnter += _ => { order.Add("world enter"); fixture.Send(false); };
            SpatialTestEvents3D.For(fixture.First).CollisionEnter += _ => order.Add("first enter");
            SpatialTestEvents3D.For(fixture.Second).CollisionEnter += _ => order.Add("second enter");
            fixture.Space.CollisionExit += _ => order.Add("world exit");
            SpatialTestEvents3D.For(fixture.First).CollisionExit += _ => order.Add("first exit");
            SpatialTestEvents3D.For(fixture.Second).CollisionExit += _ => order.Add("second exit");
            fixture.Send(true);
            fixture.Space.Update(0.1f);
            Assert.That(order.Count, Is.EqualTo(3));
            fixture.Space.Update(0.1f);
            Assert.That(order, Is.EqualTo(new[]
            {
                "world enter", "first enter", "second enter", "world exit", "first exit", "second exit",
            }));
        }

        [Test]
        public void EachColliderSettlesItsOwnRelationsAndLeavesNothingBehind()
        {
            using var fixture = new SpatialFixture3D();
            var states = new List<SpatialFixture3D.ColliderState>();
            var others = new List<ColliderHandle<Vector3>>();
            var entered = new List<ColliderHandle<Vector3>>();
            var exited = new List<ColliderHandle<Vector3>>();
            SpatialTestEvents3D.For(fixture.First).CollisionEnter += pair => entered.Add(pair.Other(fixture.First));
            SpatialTestEvents3D.For(fixture.First).CollisionExit += pair => exited.Add(pair.Other(fixture.First));
            for (var index = 0; index < 5; index++)
            {
                states.Add(new SpatialFixture3D.ColliderState());
                others.Add(SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                    fixture.Bindings(states[index])), new object()));
                fixture.Notify(new CollisionNotification<Vector3>(index % 2 == 0
                        ? new CollisionPair<Vector3>(fixture.First, others[index])
                        : new CollisionPair<Vector3>(others[index], fixture.First), false, CollisionPhase.Enter,
                            index + 1));
            }
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(others[3], others[4]), false,
                CollisionPhase.Enter, 10));
            fixture.Space.Update(0.1f);
            Assert.That(entered, Is.EqualTo(others));

            // Disposal ends a relation without an exit; a lost object and a native exit end only their own pairs.
            others[0].Dispose();
            states[1].Alive = false;
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(others[2], fixture.First),
                false,
                CollisionPhase.Exit, 3));
            fixture.Space.Update(0.1f);
            Assert.That(others[1].IsDisposed, Is.False);
            Assert.That(others[1].IsConnected, Is.False);
            Assert.That(exited, Is.EquivalentTo(new[] { others[1], others[2] }));

            fixture.First.Enabled = false;
            fixture.Space.Update(0.1f);
            Assert.That(exited, Is.EquivalentTo(new[] { others[1], others[2], others[3], others[4] }));

            // The pair between the other colliders never involved the disabled one.
            var unrelated = 0;
            SpatialTestEvents3D.For(others[3]).CollisionExit += _ => unrelated++;
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(others[4], others[3]), false,
                CollisionPhase.Exit, 10));
            fixture.Space.Update(0.1f);
            Assert.That(unrelated, Is.EqualTo(1));

            fixture.First.Enabled = true;
            fixture.Space.Update(0.1f);
            var pair = new CollisionPair<Vector3>(fixture.First, others[3]);
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Enter, 20));
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Exit, 4));
            fixture.Space.Update(0.1f);
            Assert.That(entered.Count, Is.EqualTo(6));
            Assert.That(exited.Count, Is.EqualTo(4));
            fixture.Notify(new CollisionNotification<Vector3>(pair, false, CollisionPhase.Exit, 20));
            fixture.Space.Update(0.1f);
            Assert.That(exited.Count, Is.EqualTo(5));
        }

        [Test]
        public void TriggerChangeThatKeepsThePairKindNeitherDropsTheStartNorEndsTheRelation([Values] bool reverse)
        {
            using var fixture = new SpatialFixture3D();
            var pair = reverse
                ? new CollisionPair<Vector3>(fixture.Second, fixture.First)
                : new CollisionPair<Vector3>(fixture.First, fixture.Second);
            var events = new List<string>();
            fixture.Space.TriggerEnter += _ => events.Add("enter");
            fixture.Space.TriggerExit += _ => events.Add("exit");
            fixture.First.IsTrigger = true;
            fixture.Space.Update(0.1f);
            fixture.Notify(new CollisionNotification<Vector3>(pair, true, CollisionPhase.Enter, 1));
            fixture.Second.IsTrigger = true;
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter" }));

            // The second collider now keeps the kind alone.
            fixture.First.IsTrigger = false;
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter" }));
            fixture.Notify(new CollisionNotification<Vector3>(pair, true, CollisionPhase.Exit, 1));
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter", "exit" }));
        }

        [Test]
        public void StartReceivedBeforeTheFirstUpdateOfACreatedTriggerIsDelivered()
        {
            using var fixture = new SpatialFixture3D();
            var state = new SpatialFixture3D.ColliderState();
            state.Trigger.Value = true;
            var sensor = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(state)), new object());
            var enters = 0;
            SpatialTestEvents3D.For(sensor).TriggerEnter += _ => enters++;
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(sensor, fixture.Second), true,
                CollisionPhase.Enter, 1));
            fixture.Space.Update(0.1f);
            fixture.Space.Update(0.1f);
            Assert.That(enters, Is.EqualTo(1));
        }

        [Test]
        public void InterruptedUpdateKeepsAQueuedStartWhoseKindIsUnchanged()
        {
            using var fixture = new SpatialFixture3D();
            var third = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            var fourth = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            third.IsTrigger = true;
            fixture.Space.Update(0.1f);
            var enters = 0;
            SpatialTestEvents3D.For(third).TriggerEnter += _ => enters++;
            SpatialTestEvents3D.For(fixture.First).CollisionEnter += _ => throw new ApplicationException("listener");
            fixture.Send(true);
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(third, fourth), true,
                CollisionPhase.Enter, 100));
            Assert.Throws<ApplicationException>(() => fixture.Space.Update(0.1f));
            Assert.That(enters, Is.Zero);
            fourth.IsTrigger = true;
            fixture.Space.Update(0.1f);
            Assert.That(enters, Is.EqualTo(1));
        }

        [TestCase("disable"), TestCase("contact"), TestCase("trigger")]
        public void InterruptedUpdateStillEndsTheRelationThatItsSettingsEnded(string change)
        {
            using var fixture = new SpatialFixture3D();
            var trigger = change == "trigger";
            var pair = new CollisionPair<Vector3>(fixture.First, fixture.Second);
            var events = new List<string>();
            fixture.First.IsTrigger = trigger;
            fixture.Space.Update(0.1f);
            Listen(fixture.Space, trigger, true, _ => events.Add("enter"));
            Listen(fixture.Space, trigger, false, _ => events.Add("exit"));
            fixture.Notify(new CollisionNotification<Vector3>(pair, trigger, CollisionPhase.Enter, 1));
            fixture.Space.Update(0.1f);

            Change(fixture, change, true);
            InterruptUpdate(fixture);
            Change(fixture, change, false);
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter", "exit" }));

            // The restored settings accept only a new relation.
            fixture.Notify(new CollisionNotification<Vector3>(pair, trigger, CollisionPhase.Enter, 2));
            fixture.Space.Update(0.1f);
            fixture.Notify(new CollisionNotification<Vector3>(pair, trigger, CollisionPhase.Exit, 2));
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter", "exit", "enter", "exit" }));
        }

        [TestCase("disable"), TestCase("contact"), TestCase("trigger")]
        public void InterruptedUpdateDropsAQueuedStartThatItsSettingsEnded(string change)
        {
            using var fixture = new SpatialFixture3D();
            var trigger = change == "trigger";
            var pair = new CollisionPair<Vector3>(fixture.First, fixture.Second);
            var events = new List<string>();
            fixture.First.IsTrigger = trigger;
            fixture.Space.Update(0.1f);
            Listen(fixture.Space, trigger, true, _ => events.Add("enter"));
            Listen(fixture.Space, trigger, false, _ => events.Add("exit"));
            fixture.Notify(new CollisionNotification<Vector3>(pair, trigger, CollisionPhase.Enter, 1));

            Change(fixture, change, true);
            InterruptUpdate(fixture);
            Change(fixture, change, false);
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.Empty);

            fixture.Notify(new CollisionNotification<Vector3>(pair, trigger, CollisionPhase.Enter, 2));
            fixture.Space.Update(0.1f);
            fixture.Notify(new CollisionNotification<Vector3>(pair, trigger, CollisionPhase.Exit, 2));
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "enter", "exit" }));
        }

        [Test]
        public void ExternalInactiveStateEndsRelationshipWithoutChangingEnabled()
        {
            using var fixture = new SpatialFixture3D();
            var exits = 0;
            fixture.Space.CollisionExit += _ => exits++;
            fixture.Send(true);
            fixture.Space.Update(0.1f);
            fixture.FirstState.Active = false;
            fixture.Space.Update(0.1f);
            Assert.That(exits, Is.EqualTo(1));
            Assert.That(fixture.First.Enabled, Is.True);
            Assert.That(fixture.First.IsValid, Is.True);
            fixture.Send(false);
            fixture.Space.Update(0.1f);
            Assert.That(exits, Is.EqualTo(1));
        }

        [TestCase(false), TestCase(true)]
        public void ValidityFailureDisconnectsBeforeUnhandledOrHandlerFailureEscapes(bool handlerThrows)
        {
            using var fixture = new SpatialFixture3D();
            var sourceFailure = new ApplicationException("validity");
            var handlerFailure = new InvalidOperationException("handler");
            if (handlerThrows) ExceptionHandler.SetHandler(_ => throw handlerFailure);
            fixture.FirstState.Check = () => throw sourceFailure;
            fixture.Second.Enabled = false;
            var observed = Assert.Catch(() => fixture.Space.Update(0.1f));
            Assert.That(observed, Is.SameAs(handlerThrows ? handlerFailure : sourceFailure));
            Assert.That(fixture.First.IsConnected, Is.False);
            Assert.That(fixture.First.IsDisposed, Is.False);
            Assert.That(fixture.FirstState.Releases, Is.EqualTo(1));
            Assert.That(fixture.Second.IsValid, Is.True);
            Assert.That(fixture.UpdateCount, Is.Zero);
            Assert.That(fixture.SecondState.Enabled.Value, Is.True);
            Assert.That(fixture.Second.Enabled, Is.False);
            fixture.Space.Update(0.1f);
            Assert.That(fixture.SecondState.Enabled.Value, Is.False);
        }

        [Test]
        public void HandledValidityFailureDisconnectsAndQueriesKeepHealthyResults()
        {
            using var fixture = new SpatialFixture3D();
            var reports = 0;
            ExceptionHandler.SetHandler(_ => reports++);
            fixture.FirstState.Check = () => throw new ApplicationException("validity");
            fixture.Overlaps.Add(fixture.First);
            fixture.Overlaps.Add(fixture.Second);
            var results = fixture.Space.OverlapSphere(System.Numerics.Vector3.Zero, 2f);
            Assert.That(results.Count, Is.EqualTo(1));
            Assert.That(results[0], Is.SameAs(fixture.Second));
            Assert.That(fixture.First.IsValid, Is.True);
            Assert.That(fixture.First.IsConnected, Is.False);
            Assert.That(reports, Is.EqualTo(1));
            Assert.That(fixture.FirstState.Releases, Is.EqualTo(1));
        }

        [TestCase(1e20f), TestCase(1e-23f)]
        public void FiniteNonzeroRayDirectionsAreNormalizedWithoutFloatOverflow(float magnitude)
        {
            using var fixture = new SpatialFixture3D();
            fixture.Space.RaycastAll(System.Numerics.Vector3.Zero, System.Numerics.Vector3.UnitX * magnitude);
            Assert.That(fixture.LastDirection, Is.EqualTo(System.Numerics.Vector3.UnitX));
        }

        [Test]
        public void AdapterIdentifiedFrameworkFailureBypassesSystemHandler()
        {
            using var fixture = new SpatialFixture3D();
            var reports = 0;
            ExceptionHandler.SetHandler(_ => reports++);
            var failure = new SpatialEngineException("Framework operation failed.", new ApplicationException());
            fixture.FirstState.Prepare = () => throw failure;
            Assert.That(Assert.Throws<SpatialEngineException>(() => fixture.Space.Update(0.1f)), Is.SameAs(failure));
            Assert.That(reports, Is.Zero);
            Assert.That(fixture.First.IsValid && fixture.Second.IsValid, Is.True);
            Assert.That(fixture.UpdateCount, Is.Zero);
        }

        [Test]
        public void HandledObjectFailureDisconnectsAndContinuesRemainingObjectsAndWorldStep()
        {
            using var fixture = new SpatialFixture3D();
            var failures = new List<Exception>();
            ExceptionHandler.SetHandler(failures.Add);
            var failure = new ApplicationException("prepare");
            var prepared = 0;
            var disposed = 0;
            var disconnected = 0;
            fixture.FirstState.Prepare = () => throw failure;
            fixture.SecondState.Prepare = () => prepared++;
            SpatialTestEvents3D.For(fixture.First).Disposed += () => disposed++;
            SpatialTestEvents3D.For(fixture.First).Disconnected += () => disconnected++;
            fixture.Space.Update(0.1f);
            Assert.That(failures, Is.EqualTo(new[] { failure }));
            Assert.That(fixture.First.IsValid, Is.True);
            Assert.That(fixture.First.IsConnected, Is.False);
            Assert.That(fixture.FirstObject.IsConnected, Is.False);
            Assert.That(fixture.FirstState.Releases, Is.Zero);
            Assert.That(prepared, Is.EqualTo(1));
            Assert.That(disposed, Is.Zero);
            Assert.That(disconnected, Is.EqualTo(1));
            Assert.That(fixture.UpdateCount, Is.EqualTo(1));
        }

        [TestCase(false), TestCase(true)]
        public void DisposalCleansEveryChildButUnhandledFailureStopsRemainingNotifications(bool handled)
        {
            using var fixture = new SpatialFixture3D();
            var calls = 0;
            var failures = new List<Exception>();
            if (handled) ExceptionHandler.SetHandler(failures.Add);
            SpatialTestEvents3D.For(fixture.First).Disposed += () => throw new ApplicationException("disposed");
            SpatialTestEvents3D.For(fixture.First).Disposed += () => calls++;
            fixture.Space.Disposed += () => calls++;
            if (handled) fixture.Dispose();
            else Assert.Throws<ApplicationException>(fixture.Dispose);
            Assert.That(fixture.First.IsDisposed && fixture.Second.IsDisposed, Is.True);
            Assert.That(fixture.FirstState.Releases, Is.EqualTo(1));
            Assert.That(fixture.SecondState.Releases, Is.EqualTo(1));
            Assert.That(fixture.Releases, Is.EqualTo(1));
            Assert.That(calls, Is.EqualTo(handled ? 2 : 0));
            Assert.That(failures.Count, Is.EqualTo(handled ? 1 : 0));
        }

        [Test]
        public void NestedValidityFailureIsNotReportedAgainOrAttributedToTheHealthyCaller()
        {
            using var fixture = new SpatialFixture3D();
            var failure = new ApplicationException("nested validity");
            var reports = 0;
            var calls = 0;
            ExceptionHandler.SetHandler(exception => { reports++; throw exception; });
            fixture.Space.CollisionEnter += _ =>
            {
                calls++;
                fixture.SecondState.Check = () => throw failure;
                var connected = fixture.Second.IsConnected;
                Assert.That(connected, Is.False);
            };
            fixture.Send(true);
            Assert.That(Assert.Throws<ApplicationException>(() => fixture.Space.Update(0.1f)), Is.SameAs(failure));
            Assert.That(reports, Is.EqualTo(1));
            Assert.That(fixture.Second.IsDisposed, Is.False);
            Assert.That(fixture.Second.IsConnected, Is.False);
            Assert.That(fixture.Space.IsValid && fixture.First.IsValid, Is.True);

            var third = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(fixture.First, third), false,
                CollisionPhase.Enter, 100));
            fixture.Space.Update(0.1f);
            Assert.That(calls, Is.EqualTo(2));
            Assert.That(reports, Is.EqualTo(1));
        }

        [Test]
        public void ColliderListenerFailureExcludesItsPairAndKeepsTheWorld(
            [Values] bool trigger, [Values] bool entering)
        {
            using var fixture = new SpatialFixture3D();
            var failures = new List<Exception>();
            ExceptionHandler.SetHandler(failures.Add);
            var failure = new ApplicationException("listener");
            var third = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            var fourth = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            var spaceCalls = 0;
            var secondCalls = 0;
            var thirdCalls = 0;
            var disposed = new List<string>();
            SpatialTestEvents3D.For(fixture.First).Disposed += () => disposed.Add("first");
            SpatialTestEvents3D.For(fixture.Second).Disposed += () => disposed.Add("second");
            fixture.First.IsTrigger = trigger;
            third.IsTrigger = trigger;
            fixture.Space.Update(0.1f);
            Listen(fixture.Space, trigger, entering, _ => spaceCalls++);
            Listen(fixture.First, trigger, entering, _ => throw failure);
            Listen(fixture.Second, trigger, entering, _ => secondCalls++);
            Listen(third, trigger, entering, _ => thirdCalls++);

            var healthy = new CollisionPair<Vector3>(third, fourth);
            fixture.Send(true, trigger);
            if (!entering) fixture.Send(false, trigger);
            fixture.Notify(new CollisionNotification<Vector3>(healthy, trigger, CollisionPhase.Enter, 100));
            if (!entering) fixture.Notify(new CollisionNotification<Vector3>(healthy, trigger, CollisionPhase.Exit,
                100));
            fixture.Space.Update(0.1f);

            Assert.That(failures, Is.EqualTo(new[] { failure }));
            Assert.That(fixture.First.IsDisposed && fixture.Second.IsDisposed, Is.True);
            Assert.That(fixture.FirstState.Releases + fixture.SecondState.Releases, Is.Zero);
            Assert.That(fixture.FirstObject.IsValid && fixture.SecondObject.IsValid, Is.True);
            Assert.That(fixture.FirstObject.IsConnected || fixture.SecondObject.IsConnected, Is.False);
            Assert.That(disposed, Is.EqualTo(new[] { "first", "second" }));
            Assert.That(secondCalls, Is.Zero);
            Assert.That(spaceCalls, Is.EqualTo(2));
            Assert.That(thirdCalls, Is.EqualTo(1));
            Assert.That(fixture.Space.IsValid && third.IsValid && fourth.IsValid, Is.True);
            Assert.That(fixture.Releases, Is.Zero);
        }

        [Test]
        public void SpaceListenerFailureEndsOnlyItsOwnSubscription(
            [Values] bool trigger, [Values] bool entering)
        {
            using var fixture = new SpatialFixture3D();
            var failures = new List<Exception>();
            ExceptionHandler.SetHandler(failures.Add);
            var failure = new ApplicationException("listener");
            var failingCalls = 0;
            var calls = new List<string>();
            fixture.First.IsTrigger = trigger;
            fixture.Space.Update(0.1f);
            Listen(fixture.Space, trigger, entering, _ =>
            {
                failingCalls++;
                throw failure;
            });
            Listen(fixture.Space, trigger, entering, _ => calls.Add("space"));
            Listen(fixture.First, trigger, entering, _ => calls.Add("first"));
            Listen(fixture.Second, trigger, entering, _ => calls.Add("second"));

            for (var step = 0; step < 2; step++)
            {
                fixture.Send(true, trigger);
                fixture.Send(false, trigger);
                fixture.Space.Update(0.1f);
            }

            Assert.That(failures, Is.EqualTo(new[] { failure }));
            Assert.That(failingCalls, Is.EqualTo(1));
            Assert.That(calls, Is.EqualTo(new[] { "space", "first", "second", "space", "first", "second" }));
            Assert.That(fixture.Space.IsValid && fixture.First.IsValid && fixture.Second.IsValid, Is.True);
            Assert.That(fixture.FirstState.Releases + fixture.SecondState.Releases + fixture.Releases, Is.Zero);
        }

        [Test]
        public void UnhandledListenerFailureIsSettledBeforeItStopsTheUpdate(
            [Values] bool fromSpace, [Values] bool handlerThrows)
        {
            using var fixture = new SpatialFixture3D();
            var failure = new ApplicationException("listener");
            var handlerFailure = new InvalidOperationException("handler");
            if (handlerThrows) ExceptionHandler.SetHandler(_ => throw handlerFailure);
            var third = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            var fourth = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            var failingCalls = 0;
            var secondCalls = 0;
            var thirdCalls = 0;
            void Fail(CollisionPair<Vector3> pair)
            {
                failingCalls++;
                throw failure;
            }

            if (fromSpace) fixture.Space.CollisionEnter += Fail;
            else SpatialTestEvents3D.For(fixture.First).CollisionEnter += Fail;
            SpatialTestEvents3D.For(fixture.Second).CollisionEnter += _ => secondCalls++;
            SpatialTestEvents3D.For(third).CollisionEnter += _ => thirdCalls++;
            fixture.Send(true);
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(third, fourth), false,
                CollisionPhase.Enter, 100));

            var observed = Assert.Catch(() => fixture.Space.Update(0.1f));
            Assert.That(observed, Is.SameAs(handlerThrows ? handlerFailure : failure));
            Assert.That(fixture.First.IsDisposed, Is.EqualTo(!fromSpace));
            Assert.That(fixture.Second.IsDisposed, Is.EqualTo(!fromSpace));
            Assert.That(fixture.FirstState.Releases + fixture.SecondState.Releases, Is.Zero);
            Assert.That(secondCalls + thirdCalls, Is.Zero);
            Assert.That(fixture.Space.IsValid && third.IsValid && fourth.IsValid, Is.True);

            // The pair that was still queued is delivered by the next update without the ended subscription.
            fixture.Space.Update(0.1f);
            Assert.That(failingCalls, Is.EqualTo(1));
            Assert.That(thirdCalls, Is.EqualTo(1));
            Assert.That(secondCalls, Is.Zero);
        }

        [Test]
        public void ReadFailureInsideAListenerDisconnectsOnlyTheFailedObject(
            [Values] bool fromSpace, [Values] bool inPair, [Values] bool caught)
        {
            using var fixture = new SpatialFixture3D();
            var failures = new List<Exception>();
            ExceptionHandler.SetHandler(failures.Add);
            var failure = new ApplicationException("pose");
            var state = new SpatialFixture3D.ColliderState();
            var failed = fixture.Create(new ColliderBindings3D(
                new SpatialProperty<Transform3D>(() => throw failure, _ => { }),
                state.Enabled.Property, state.Trigger.Property,
                () => state.Alive, (_, _) => { }, () => state.Releases++));
            var third = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            var calls = 0;
            var laterCalls = 0;
            void Read(CollisionPair<Vector3> pair)
            {
                calls++;
                if (!failed.IsConnected) return;
                try { _ = failed.Pose; }
                catch (InvalidOperationException) when (caught) { }
            }

            if (fromSpace) fixture.Space.CollisionEnter += Read;
            else SpatialTestEvents3D.For(fixture.Second).CollisionEnter += Read;
            SpatialTestEvents3D.For(fixture.Second).CollisionEnter += _ => laterCalls++;
            fixture.Notify(
                new CollisionNotification<Vector3>(new CollisionPair<Vector3>(inPair ? failed : fixture.First,
                fixture.Second), false, CollisionPhase.Enter, 1));
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(third, fixture.Second), false,
                CollisionPhase.Enter, 2));
            fixture.Space.Update(0.1f);

            Assert.That(failures, Is.EqualTo(new[] { failure }));
            Assert.That(failed.IsValid, Is.True);
            Assert.That(failed.IsConnected, Is.False);
            Assert.That(state.Releases, Is.Zero);
            Assert.That(fixture.Space.IsValid && fixture.First.IsValid, Is.True);
            Assert.That(fixture.Second.IsValid && third.IsValid, Is.True);
            Assert.That(calls, Is.EqualTo(2));

            // A failed binding ends only the connection, so the interrupted notification goes on.
            Assert.That(laterCalls, Is.EqualTo(2));
        }

        [Test]
        public void UsingADisposedHandleIsAFailureOfTheListener([Values] bool fromSpace)
        {
            using var fixture = new SpatialFixture3D();
            var failures = new List<Exception>();
            ExceptionHandler.SetHandler(failures.Add);
            var third = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            third.Dispose();
            var calls = 0;
            void Read(CollisionPair<Vector3> pair)
            {
                calls++;
                _ = third.Pose;
            }

            if (fromSpace) fixture.Space.CollisionEnter += Read;
            else SpatialTestEvents3D.For(fixture.First).CollisionEnter += Read;
            for (var step = 0; step < 2; step++)
            {
                fixture.Send(true);
                fixture.Send(false);
                fixture.Space.Update(0.1f);
            }

            Assert.That(failures.Count, Is.EqualTo(1));
            Assert.That(failures[0], Is.TypeOf<ObjectDisposedException>());
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(fixture.First.IsDisposed, Is.EqualTo(!fromSpace));
            Assert.That(fixture.Second.IsDisposed, Is.EqualTo(!fromSpace));
            Assert.That(fixture.Space.IsValid, Is.True);
        }

        [Test]
        public void FrameworkFailureInsideAListenerChangesNothing()
        {
            using var fixture = new SpatialFixture3D();
            var reports = 0;
            ExceptionHandler.SetHandler(_ => reports++);
            var failure = new SpatialEngineException("Framework operation failed.", new ApplicationException());
            var calls = 0;
            fixture.Space.CollisionEnter += _ =>
            {
                if (++calls == 1) throw failure;
            };
            fixture.Send(true);
            fixture.Send(false);
            Assert.That(Assert.Throws<SpatialEngineException>(() => fixture.Space.Update(0.1f)), Is.SameAs(failure));
            fixture.Send(true);
            fixture.Space.Update(0.1f);
            Assert.That(calls, Is.EqualTo(2));
            Assert.That(reports, Is.Zero);
            Assert.That(fixture.Space.IsValid && fixture.First.IsValid && fixture.Second.IsValid, Is.True);
        }

        [TestCase("handled"), TestCase("unhandled"), TestCase("handler throws")]
        public void InvalidAdapterNotificationIsDroppedAloneAndKeepsTheWorld(string policy)
        {
            using var fixture = new SpatialFixture3D();
            using var foreign = new SpatialFixture3D();
            var failures = new List<Exception>();
            var handlerFailure = new ApplicationException("handler");
            if (policy == "handled") ExceptionHandler.SetHandler(failures.Add);
            else if (policy == "handler throws") ExceptionHandler.SetHandler(_ => throw handlerFailure);
            var enters = 0;
            fixture.Space.CollisionEnter += _ => enters++;
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(fixture.First, foreign.First),
                false,
                CollisionPhase.Enter, 1));
            fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(fixture.First, fixture.Second),
                false,
                CollisionPhase.Enter, 2));

            if (policy == "handled")
            {
                fixture.Space.Update(0.1f);
                Assert.That(failures.Count, Is.EqualTo(1));
                Assert.That(failures[0], Is.TypeOf<InvalidOperationException>());
            }
            else
            {
                var observed = Assert.Catch(() => fixture.Space.Update(0.1f));
                if (policy == "unhandled") Assert.That(observed, Is.TypeOf<InvalidOperationException>());
                else Assert.That(observed, Is.SameAs(handlerFailure));
                Assert.That(enters, Is.Zero);
                fixture.Space.Update(0.1f);
            }

            Assert.That(enters, Is.EqualTo(1));
            Assert.That(fixture.Space.IsValid && fixture.First.IsValid && fixture.Second.IsValid, Is.True);
            Assert.That(foreign.Space.IsValid && foreign.First.IsValid, Is.True);
            Assert.That(fixture.Releases + fixture.FirstState.Releases + fixture.SecondState.Releases, Is.Zero);
        }

        [TestCase("handled"), TestCase("unhandled"), TestCase("handler throws")]
        public void AdapterStepFailureEndsOnlyThatUpdateAndKeepsTheWorld(string policy)
        {
            using var fixture = new SpatialFixture3D();
            var third = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            var fourth = SpatialTestEvents3D.Bind(fixture.Space, new ColliderObject3D(fixture.Space.Agency,
                fixture.Bindings(new SpatialFixture3D.ColliderState())), new object());
            var failures = new List<Exception>();
            var stepFailure = new ApplicationException("step");
            var handlerFailure = new InvalidOperationException("handler");
            var events = new List<string>();
            fixture.Space.CollisionEnter += _ => events.Add("enter");
            fixture.Space.CollisionExit += _ => events.Add("exit");
            fixture.Send(true);
            fixture.Space.Update(0.1f);
            events.Clear();
            if (policy == "handled") ExceptionHandler.SetHandler(failures.Add);
            else if (policy == "handler throws") ExceptionHandler.SetHandler(_ => throw handlerFailure);

            // The failed step leaves an applied disable and a reported start undelivered.
            fixture.First.Enabled = false;
            fixture.OnUpdate = _ =>
            {
                fixture.Notify(new CollisionNotification<Vector3>(new CollisionPair<Vector3>(third, fourth), false,
                    CollisionPhase.Enter, 100));
                throw stepFailure;
            };
            if (policy == "handled")
            {
                fixture.Space.Update(0.1f);
                Assert.That(failures, Is.EqualTo(new[] { stepFailure }));
            }
            else
            {
                var observed = Assert.Catch(() => fixture.Space.Update(0.1f));
                Assert.That(observed, Is.SameAs(policy == "unhandled" ? stepFailure : (Exception)handlerFailure));
            }

            Assert.That(events, Is.Empty);
            Assert.That(fixture.Space.IsValid && fixture.First.IsValid && fixture.Second.IsValid, Is.True);
            Assert.That(third.IsValid && fourth.IsValid, Is.True);
            Assert.That(fixture.Releases, Is.Zero);
            fixture.OnUpdate = null;
            fixture.Space.Update(0.1f);
            Assert.That(events, Is.EqualTo(new[] { "exit", "enter" }));
        }

        private static void Change(SpatialFixture3D fixture, string change, bool ended)
        {
            if (change == "disable") fixture.First.Enabled = !ended;
            else fixture.First.IsTrigger = ended != (change == "trigger");
        }

        // The settings are applied before the engine step fails, so nothing is delivered.
        private static void InterruptUpdate(SpatialFixture3D fixture)
        {
            fixture.OnUpdate = _ => throw new SpatialEngineException("Native step failed.", new ApplicationException());
            Assert.Throws<SpatialEngineException>(() => fixture.Space.Update(0.1f));
            fixture.OnUpdate = null;
        }

        private static void Listen(
            CollisionSpace<Vector3> space, bool trigger, bool entering, Action<CollisionPair<Vector3>> listener)
        {
            if (trigger && entering) space.TriggerEnter += listener;
            else if (trigger) space.TriggerExit += listener;
            else if (entering) space.CollisionEnter += listener;
            else space.CollisionExit += listener;
        }

        private static void Listen(
            ColliderHandle3D collider, bool trigger, bool entering, Action<CollisionPair<Vector3>> listener)
        {
            if (trigger && entering) SpatialTestEvents3D.For(collider).TriggerEnter += listener;
            else if (trigger) SpatialTestEvents3D.For(collider).TriggerExit += listener;
            else if (entering) SpatialTestEvents3D.For(collider).CollisionEnter += listener;
            else SpatialTestEvents3D.For(collider).CollisionExit += listener;
        }
    }
}
