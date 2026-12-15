using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;
using Selection = BlackThunder.UniEngine.SelectionSystem.SelectionSystem;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SelectionSystem"), NonParallelizable]
    public class SelectionTests
    {
        private SpatialFixture3D _world;

        internal class TestRay : RaySelector
        {
            public List<ColliderHandle> Candidates { get; } = new();
            public object View { get; set; }
            protected override object QueryIdentity => (base.QueryIdentity, View);
            protected override IEnumerable<ColliderHandle> FindCandidates() => Candidates;
        }

        private class TestRectangle : RectangularSelector
        {
            public List<ColliderHandle> Candidates { get; } = new();
            protected override IEnumerable<ColliderHandle> FindCandidates() => Candidates;
        }

        private class EqualHandle : ColliderHandle3D
        {
            public EqualHandle(SpatialFixture3D world)
                : base(world.Space, new object()) => Connect(CreateColliderObject(world));
            public override bool Equals(object value) => value is EqualHandle;
            public override int GetHashCode() => 1;
        }


        [SetUp]
        public void SetUp() => _world = new SpatialFixture3D();

        [TearDown]
        public void TearDown() => _world.Dispose();

        private static ColliderObject3D CreateColliderObject(SpatialFixture3D world) =>
            new(world.Agency, world.Bindings(new SpatialFixture3D.ColliderState()));

        internal static ColliderHandle3D CreateCollider(
            SpatialFixture3D world, object subject = null, Action disposed = null)
        {
            var handle = new ColliderHandle3D(world.Space, subject ?? new object(),
                new ColliderCallbacks<Vector3>(disposed: disposed));
            handle.Connect(CreateColliderObject(world));
            return handle;
        }

        [TestCase(SelectType.Clean), TestCase(SelectType.Additional), TestCase(SelectType.Subtractive)]
        public void SetOperationsAndEmptyInputs(SelectType type)
        {
            using var first = CreateCollider(_world);
            using var second = CreateCollider(_world);
            using var third = CreateCollider(_world);
            using var system = new Selection();
            system.Select(new[] { first, second });
            system.Select(new[] { second, third, third }, type);
            var expected = type == SelectType.Clean ? new[] { second, third }
                : type == SelectType.Additional ? new[] { first, second, third } : new[] { first };
            Assert.That(system.Selections, Is.EqualTo(expected));
            system.Select(Array.Empty<ColliderHandle>(), type);
            Assert.That(system.Selections, type == SelectType.Clean ? Is.Empty : Is.EqualTo(expected));
        }

        [Test]
        public void PhysicalWallsCannotBeSelectedAndDoNotHideOtherCandidates()
        {
            _world.Space.SetBounds(new SpatialBounds<Vector3>(-Vector3.One, Vector3.One), SpatialBoundsMode.Physical);
            var walls = _world.Agency.ColliderObjects.Where(c => _world.Space.FindCollider(c)?.Subject == _world.Space).ToArray();
            Assert.That(walls.Length, Is.EqualTo(6));
            var ray = new TestRay();
            var rectangle = new TestRectangle();
            using var selection = new Selection();
            ray.Candidates.AddRange(walls.Select(_world.Space.FindCollider));
            Assert.That(ray.Select(), Is.Empty);
            ray.Candidates.Add(_world.First);
            rectangle.Candidates.AddRange(ray.Candidates);
            selection.Select(ray.Candidates);
            Assert.That(ray.Select(), Is.EqualTo(new[] { _world.First }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { _world.First }));
            Assert.That(rectangle.Select(), Is.EqualTo(new[] { _world.First }));
            Assert.That(selection.Selections, Is.EqualTo(new[] { _world.First }));
        }

        [Test]
        public void IdentityIsTheHandleReferenceAndInvalidCandidatesAreSkipped()
        {
            using var first = new EqualHandle(_world);
            using var second = new EqualHandle(_world);
            var dead = CreateCollider(_world);
            dead.Dispose();
            using var system = new Selection();
            system.Select(new ColliderHandle[] { first, first, null, dead, second });
            Assert.That(system.Selections.Count, Is.EqualTo(2));
            Assert.That(system.Selections[0], Is.SameAs(first));
            Assert.That(system.Selections[1], Is.SameAs(second));
        }

        [Test]
        public void ChangesAreCommittedBeforeNotificationAndPreviousSnapshotsStayStable()
        {
            using var first = CreateCollider(_world);
            using var second = CreateCollider(_world);
            using var system = new Selection();
            var changes = new List<SelectionChange>();
            system.Changed += change =>
            {
                Assert.That(system.Selections, Is.SameAs(change.Selections));
                changes.Add(change);
            };
            system.Select(new[] { first });
            system.Select(new[] { first, first });
            system.Select(new[] { second }, SelectType.Additional);
            system.Select(new[] { first }, SelectType.Subtractive);
            Assert.That(changes.Count, Is.EqualTo(3));
            Assert.That(changes[0].Selections, Is.EqualTo(new[] { first }));
            Assert.That(changes[1].Added, Is.EqualTo(new[] { second }));
            Assert.That(changes[2].Removed, Is.EqualTo(new[] { first }));
            Assert.Throws<NotSupportedException>(() => ((IList<ColliderHandle>)changes[0].Selections).Clear());
        }

        [Test]
        public void HandleDisposalRemovesItFromIndependentSystemsWithoutOwningOtherHandles()
        {
            var handle = CreateCollider(_world);
            using var survivor = CreateCollider(_world);
            using var first = new Selection();
            using var second = new Selection();
            first.Select(new[] { handle, survivor });
            second.Select(new[] { handle });
            handle.Dispose();
            Assert.That(first.Selections, Is.EqualTo(new[] { survivor }));
            Assert.That(second.Selections, Is.Empty);
            first.Dispose();
            Assert.That(survivor.IsDisposed, Is.False);
            Assert.That(first.Selections, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => first.Clear());
        }

        [Test]
        public void ReentrantSelectionChangesDeliverSnapshotsInOrder()
        {
            using var handle = CreateCollider(_world);
            using var system = new Selection();
            var counts = new List<int>();
            system.Changed += change => { if (change.Added.Count != 0) handle.Dispose(); };
            system.Changed += change => counts.Add(change.Selections.Count);
            system.Select(new[] { handle });
            Assert.That(counts, Is.EqualTo(new[] { 1, 0 }));
            Assert.That(system.Selections, Is.Empty);
        }

        [Test]
        public void ThrowingDisposalListenerDoesNotPreventSelectionCleanup()
        {
            var handle = CreateCollider(_world, disposed: () => throw new InvalidOperationException("listener"));
            using var system = new Selection();
            system.Select(new[] { handle });
            Assert.Throws<InvalidOperationException>(() => handle.Dispose());
            Assert.That(system.Selections, Is.Empty);
            Assert.That(handle.IsDisposed, Is.True);
            Assert.DoesNotThrow(handle.Dispose);
        }

        [Test]
        public void RethrownChangeFailureStopsPropagationAndRemovesTheFailedListener()
        {
            using var handle = CreateCollider(_world);
            var system = new Selection();
            var count = 0;
            Action<SelectionChange> failure = _ => throw new InvalidOperationException("listener");
            system.Changed += failure;
            system.Changed += _ => count++;
            Assert.Throws<InvalidOperationException>(() => system.Select(new[] { handle }));
            Assert.That(count, Is.Zero);
            Assert.That(system.Selections, Is.EqualTo(new[] { handle }));
            system.Clear();
            Assert.That(count, Is.EqualTo(1));
            system.Dispose();
        }

        [Test]
        public void AcceptedFailureContinuesAndDisconnectsOnlyTheFailedListener()
        {
            using var handle = CreateCollider(_world);
            using var system = new Selection();
            var reports = 0;
            var calls = 0;
            system.Changed += _ => throw new InvalidOperationException("listener");
            system.Changed += _ => calls++;
            BlackThunder.UniEngine.Infrastructure.ExceptionHandler.SetHandler(_ => reports++);
            try
            {
                system.Select(new[] { handle });
                system.Clear();
                Assert.That(reports, Is.EqualTo(1));
                Assert.That(calls, Is.EqualTo(2));
            }
            finally { BlackThunder.UniEngine.Infrastructure.ExceptionHandler.SetHandler(null); }
        }

        [Test]
        public void RemovedListenersStopImmediatelyAndNewListenersWaitForTheNextChange()
        {
            using var handle = CreateCollider(_world);
            using var system = new Selection();
            var removed = 0;
            var added = 0;
            var first = true;
            Action<SelectionChange> later = _ => removed++;
            Action<SelectionChange> next = _ => added++;
            system.Changed += _ =>
            {
                if (!first) return;
                first = false;
                system.Changed -= later;
                system.Changed += next;
            };
            system.Changed += later;
            system.Select(new[] { handle });
            Assert.That(removed, Is.Zero);
            Assert.That(added, Is.Zero);
            system.Clear();
            Assert.That(added, Is.EqualTo(1));
        }

        [Test]
        public void DisposalDuringChangeStopsRemainingListenersAndKeepsTargetsAlive()
        {
            using var handle = CreateCollider(_world);
            var system = new Selection();
            var later = 0;
            system.Changed += _ => system.Dispose();
            system.Changed += _ => later++;
            system.Select(new[] { handle });
            Assert.That(system.Selections, Is.Empty);
            Assert.That(later, Is.Zero);
            Assert.That(handle.IsDisposed, Is.False);
        }

        [Test]
        public void HandleDisposalCleansEverySystemBeforePropagatingObserverFailure()
        {
            var handle = CreateCollider(_world);
            using var first = new Selection();
            using var second = new Selection();
            first.Select(new[] { handle });
            second.Select(new[] { handle });
            first.Changed += _ => throw new InvalidOperationException("cleanup observer");
            Assert.Throws<InvalidOperationException>(() => handle.Dispose());
            Assert.That(first.Selections, Is.Empty);
            Assert.That(second.Selections, Is.Empty);
        }

        [Test]
        public void InvalidOrThrowingInputsPreserveTheSelection()
        {
            using var handle = CreateCollider(_world);
            using var system = new Selection();
            system.Select(new[] { handle });
            Assert.Throws<ArgumentNullException>(() => system.Select(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => system.Select(new[] { handle }, (SelectType)99));
            IEnumerable<ColliderHandle> Broken()
            {
                yield return handle;
                throw new InvalidOperationException("input");
            }
            Assert.Throws<InvalidOperationException>(() => system.Select(Broken()));
            Assert.That(system.Selections, Is.EqualTo(new[] { handle }));
        }

        [Test]
        public void RayNextCyclesDistinctLiveCandidatesAndResetsForChangedConditions()
        {
            using var first = CreateCollider(_world);
            using var second = CreateCollider(_world);
            var ray = new TestRay();
            ray.Candidates.AddRange(new ColliderHandle[] { first, first, null, second });
            Assert.That(ray.Select(), Is.EqualTo(new[] { first }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { second }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { first }));
            ray.Masks = 1U;
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { first }));
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { second }));
            ray.View = new object();
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { first }));
            first.Dispose();
            Assert.That(ray.SelectNext(), Is.EqualTo(new[] { second }));
            second.Dispose();
            Assert.That(ray.SelectNext(), Is.Empty);
        }

        [Test]
        public void HubUsesTheSameApplyPathForRayReselection()
        {
            using var first = CreateCollider(_world);
            using var second = CreateCollider(_world);
            using var system = new Selection();
            var ray = new TestRay();
            ray.Candidates.AddRange(new[] { first, second });
            var hub = new SelectionHub(ray, system);
            hub.Select();
            hub.Apply(((IRaySelector)ray).SelectNext());
            Assert.That(system.Selections, Is.EqualTo(new[] { second }));
        }

        [Test]
        public void HubUsesTheCurrentSelectorAndKeepsTheSelectionWhenItIsReplaced()
        {
            using var first = CreateCollider(_world);
            using var second = CreateCollider(_world);
            using var third = CreateCollider(_world);
            using var system = new Selection();
            var ray = new TestRay();
            ray.Candidates.AddRange(new[] { first, second });
            var rectangle = new TestRectangle();
            rectangle.Candidates.Add(third);
            var hub = new SelectionHub(ray, system);
            hub.Select();

            hub.Selector = rectangle;
            Assert.That(system.Selections, Is.EqualTo(new[] { first }));
            hub.Select(SelectType.Additional);
            Assert.That(system.Selections, Is.EqualTo(new[] { first, third }));
            Assert.Throws<ArgumentNullException>(() => hub.Selector = null);
            Assert.That(hub.Selector, Is.SameAs(rectangle));

            // The ray selector continues its own sequence after the other selector was used.
            hub.Selector = ray;
            hub.Apply(ray.SelectNext());
            Assert.That(system.Selections, Is.EqualTo(new[] { second }));
        }

        [TestCase(false), TestCase(true)]
        public void ColliderDisposalRemovesOnlyThatColliderAndItsViewBecomesInvalid(bool use3D)
        {
            using var system = new Selection();
            if (use3D)
            {
                using var world = new SpatialFixture3D();
                var view = world.First.Filtered();
                system.Select(new[] { world.First, world.Second });
                world.First.Dispose();
                Assert.That(view.IsValid, Is.False);
                Assert.That(system.Selections, Is.EqualTo(new[] { world.Second }));
            }
            else
            {
                using var world = new SpatialFixture2D();
                var view = world.First.Filtered();
                system.Select(new[] { world.First, world.Second });
                world.First.Dispose();
                Assert.That(view.IsValid, Is.False);
                Assert.That(system.Selections, Is.EqualTo(new[] { world.Second }));
            }
            Assert.That(system.Selections, Is.Empty);
        }

        [Test]
        public void CollidersWithTheSameSubjectRemainSeparateSelections()
        {
            var subject = new object();
            using var first = CreateCollider(_world, subject);
            using var second = CreateCollider(_world, subject);
            using var system = new Selection();
            system.Select(new[] { first, second });
            Assert.That(system.Selections, Is.EqualTo(new[] { first, second }));
            first.Dispose();
            Assert.That(system.Selections.Single(), Is.SameAs(second));
        }

        [Test]
        public void OneSystemCanSelectBothDimensionsAndDoesNotOwnTheColliders()
        {
            using var twoD = new SpatialFixture2D();
            using var system = new Selection();
            system.Select(new ColliderHandle[] { twoD.First, _world.First });
            Assert.That(system.Selections.Count, Is.EqualTo(2));
            system.Dispose();
            Assert.That(twoD.First.IsValid && _world.First.IsValid, Is.True);
        }

        [Test]
        public void LosingTheSourceKeepsTheHandleUntilItIsDisposed()
        {
            using var system = new Selection();
            system.Select(new[] { _world.First });
            _world.FirstState.Alive = false;
            Assert.That(_world.First.IsValid, Is.True);
            Assert.That(_world.First.IsConnected, Is.False);
            Assert.That(system.Selections.Single(), Is.SameAs(_world.First));
            _world.First.Dispose();
            Assert.That(system.Selections, Is.Empty);
            system.Select(new[] { _world.First, _world.Second });
            Assert.That(system.Selections.Single(), Is.SameAs(_world.Second));
        }

        [Test]
        public void SpaceDisposalCleansEverySelectionBeforePublicCallbacks()
        {
            using var system = new Selection();
            using var first = CreateCollider(_world, disposed: () => Assert.That(system.Selections, Is.Empty));
            using var second = CreateCollider(_world);
            system.Select(new[] { first, second });
            _world.Space.Dispose();
            Assert.That(system.Selections, Is.Empty);
        }

        [Test]
        public void RethrownDisposalChangeIsReportedOnlyOnce()
        {
            using var handle = CreateCollider(_world);
            using var system = new Selection();
            system.Select(new[] { handle });
            system.Changed += _ => throw new InvalidOperationException("observer");
            var reports = 0;
            Infrastructure.ExceptionHandler.SetHandler(exception => { reports++; throw exception; });
            try
            {
                Assert.Throws<InvalidOperationException>(handle.Dispose);
                Assert.That(reports, Is.EqualTo(1));
                Assert.That(system.Selections, Is.Empty);
            }
            finally { Infrastructure.ExceptionHandler.SetHandler(null); }
        }
    }
}
