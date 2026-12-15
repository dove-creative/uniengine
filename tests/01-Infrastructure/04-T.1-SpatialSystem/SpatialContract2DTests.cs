using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class SpatialContract2DTests
    {
        [Test]
        public void PropertiesAccessExternalState()
        {
            using var fixture = new SpatialFixture2D();
            var pose = new Transform2D(new Vector2(2f, 4f), 90f);
            fixture.First.Pose = pose;
            fixture.First.Enabled = false;
            fixture.First.IsTrigger = true;
            fixture.First.Layers = 9;
            Assert.That(fixture.FirstState.Enabled.Value, Is.True);
            Assert.That(fixture.FirstState.Trigger.Value, Is.False);
            fixture.Space.Update(0.01f);
            Assert.That(fixture.FirstState.Pose.Value, Is.EqualTo(pose));
            Assert.That(fixture.FirstState.Enabled.Value, Is.False);
            Assert.That(fixture.FirstState.Trigger.Value, Is.True);
            Assert.That(fixture.FirstState.Layers.Value, Is.EqualTo(9));
            fixture.FirstState.Enabled.Value = true;
            Assert.That(fixture.First.Enabled, Is.True);
        }

        [Test]
        public void QueriesPreserveHandlesSortHitsAndSnapshotAllResults()
        {
            using var fixture = new SpatialFixture2D();
            for (var index = 40; index >= 1; index--)
                fixture.Hits.Add(new SpatialRaycastHit<Vector2>(fixture.First, Vector2.UnitX * index, -Vector2.UnitX,
                    index));
            fixture.First.Layers = fixture.Second.Layers = 1U << 9;
            fixture.Space.Update(0.01f);
            var filter = new SpatialQueryFilter(1U << 9, false);
            var hits = fixture.Space.RaycastAll(Vector2.Zero, Vector2.UnitX * 8f, 100f, filter);
            Assert.That(hits.Count, Is.EqualTo(40));
            Assert.That(hits[0].Distance, Is.EqualTo(1f));
            Assert.That(hits[39].Distance, Is.EqualTo(40f));
            Assert.That(hits[0].Collider, Is.SameAs(fixture.First));
            Assert.That(hits[0].Point, Is.EqualTo(Vector2.UnitX));
            Assert.That(hits[0].Normal, Is.EqualTo(-Vector2.UnitX));
            Assert.That(fixture.LastDirection, Is.EqualTo(Vector2.UnitX));
            Assert.That(fixture.LastFilter.LayerMask, Is.EqualTo(1 << 9));
            Assert.That(fixture.LastFilter.IncludeTriggers, Is.False);
            Assert.That(fixture.Space.Raycast(Vector2.Zero, Vector2.UnitX, out var nearest), Is.True);
            Assert.That(nearest.Distance, Is.EqualTo(1f));
            fixture.Hits.Clear();
            Assert.That(hits.Count, Is.EqualTo(40));
            Assert.That(fixture.Space.Raycast(Vector2.Zero, Vector2.UnitX, out _), Is.False);
            fixture.Overlaps.AddRange(new[] { fixture.First, fixture.Second, fixture.First });
            var overlaps = fixture.Space.OverlapCircle(Vector2.Zero, 2f, filter);
            Assert.That(overlaps, Is.EqualTo(new[] { fixture.First, fixture.Second }));
            Assert.That(fixture.Space.OverlapPoint(Vector2.One, filter), Is.EqualTo(overlaps));
            Assert.That(fixture.LastPoint, Is.EqualTo(Vector2.One));
            fixture.Space.OverlapBox(new Transform2D(new Vector2(2f, 4f), 90f), Vector2.One, filter);
            fixture.Space.OverlapCapsule(
                new Transform2D(Vector2.Zero, 30f),
                Vector2.One,
                CapsuleDirection2D.Horizontal,
                filter);
            Assert.That(fixture.LastFilter.IncludeTriggers, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PairTransitionsDeduplicateBothSidesAndKeepExitReentry(bool trigger)
        {
            using var fixture = new SpatialFixture2D();
            var events = new List<string>();
            void FirstEnter(CollisionPair<Vector2> pair)
            {
                Assert.That(pair.Other(fixture.First), Is.SameAs(fixture.Second));
                events.Add("first enter");
            }
            fixture.First.IsTrigger = trigger;
            fixture.Space.Update(0.01f);
            if (trigger)
            {
                SpatialTestEvents2D.For(fixture.First).TriggerEnter += FirstEnter;
                SpatialTestEvents2D.For(fixture.First).TriggerExit += pair => events.Add("first exit");
                SpatialTestEvents2D.For(fixture.Second).TriggerEnter += pair => events.Add("second enter");
                SpatialTestEvents2D.For(fixture.Second).TriggerExit += pair => events.Add("second exit");
            }
            else
            {
                SpatialTestEvents2D.For(fixture.First).CollisionEnter += FirstEnter;
                SpatialTestEvents2D.For(fixture.First).CollisionExit += pair => events.Add("first exit");
                SpatialTestEvents2D.For(fixture.Second).CollisionEnter += pair => events.Add("second enter");
                SpatialTestEvents2D.For(fixture.Second).CollisionExit += pair => events.Add("second exit");
            }
            fixture.Send(false, trigger);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            fixture.Send(true, trigger);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            fixture.Send(true, trigger, true);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            fixture.Send(false, trigger, true);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            fixture.Send(false, trigger);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            fixture.Send(true, trigger);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);

            // The exit named the pair in the opposite order, and the callbacks follow the order of each notification.
            Assert.That(events, Is.EqualTo(new[]
            {
                "first enter", "second enter", "second exit", "first exit", "first enter", "second enter",
            }));
            Assert.That(fixture.QueryCount, Is.Zero);
        }

        [Test]
        public void DisposalDuringNotificationStopsLaterCallbacks()
        {
            using var fixture = new SpatialFixture2D();
            var calls = 0;
            SpatialTestEvents2D.For(fixture.First).CollisionEnter += pair => fixture.First.Dispose();
            SpatialTestEvents2D.For(fixture.Second).CollisionEnter += pair => calls++;
            fixture.Send(true);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            Assert.That(calls, Is.Zero);
            fixture.Send(false);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            Assert.That(calls, Is.Zero);
        }

        [Test]
        public void LossAndDisposalReleaseOnceAndIgnoreLateNotifications()
        {
            using var fixture = new SpatialFixture2D();
            var calls = 0;
            SpatialTestEvents2D.For(fixture.Second).CollisionEnter += pair => calls++;
            fixture.FirstState.Alive = false;
            Assert.That(fixture.First.IsValid, Is.True);
            Assert.That(fixture.First.IsConnected, Is.False);
            Assert.Throws<InvalidOperationException>(() => _ = fixture.First.Pose);
            fixture.First.Dispose();
            Assert.That(fixture.FirstState.Releases, Is.EqualTo(1));
            fixture.Send(true);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            Assert.That(calls, Is.Zero);
            fixture.Alive = false;
            Assert.That(fixture.Space.IsValid, Is.True);
            Assert.That(fixture.Space.IsConnected, Is.False);
            Assert.That(fixture.Second.IsConnected, Is.False);
            fixture.Send(true);
            if (fixture.Space.IsValid) fixture.Space.Update(0.01f);
            Assert.That(calls, Is.Zero);
            Assert.That(fixture.Disconnects, Is.EqualTo(1));
            Assert.That(fixture.SecondState.Alive, Is.True);
            Assert.That(fixture.SecondState.Releases, Is.EqualTo(1));
        }

        [Test]
        public void InvalidValuesAndForeignResultsFailBeforeMutation()
        {
            using var fixture = new SpatialFixture2D();
            using var other = new SpatialFixture2D();
            Assert.Throws<ArgumentNullException>(() => fixture.Space.CreateBoxCollider(null, Vector2.One));
            Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Space.RaycastAll(Vector2.Zero, Vector2.Zero));
            fixture.Overlaps.Add(other.First);
            Assert.Throws<InvalidOperationException>(() => fixture.Space.OverlapCircle(Vector2.Zero, 1f));
            Assert.Throws<InvalidOperationException>(() => fixture.Space.OverlapPoint(Vector2.Zero));
            Assert.Throws<InvalidOperationException>(
                () => fixture.Space.QueryScreen(ScreenProjection.Point(Vector2.Zero)));
            fixture.Notify(new CollisionNotification<Vector2>(new CollisionPair<Vector2>(fixture.First, other.First),
                false,
                true ? CollisionPhase.Enter : CollisionPhase.Exit, 1));
            Assert.Throws<InvalidOperationException>(() => fixture.Space.Update(0.01f));
            Assert.That(other.First.IsValid, Is.True);
        }
    }
}
