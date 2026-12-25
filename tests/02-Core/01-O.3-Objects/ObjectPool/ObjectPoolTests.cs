using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Infrastructure;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [NonParallelizable]
    public class ObjectPoolTests
    {
        // Internal
        private class Item : IReusable
        {
            public object Value { get; set; }
            public int Resets { get; private set; }
            public Action Resetting { get; set; }

            public void Reset()
            {
                Resets++;
                Resetting?.Invoke();
                Value = null;
            }

            // Equal to every other item, so the pool has to compare the instances themselves.
            public override bool Equals(object obj) => obj is Item;
            public override int GetHashCode() => 0;
        }

        private class DisposableItem : Item, IDisposable
        {
            public int Disposals { get; private set; }
            public Action Disposing { get; set; }

            public void Dispose()
            {
                Disposals++;
                Disposing?.Invoke();
            }
        }


        // Content --------------------
        // Setup
        [SetUp]
        public void SetUp() => ExceptionHandler.SetHandler(null);

        [TearDown]
        public void TearDown() => ExceptionHandler.SetHandler(null);

        // Rental
        // O1: A pool needs a create function and room for at least one object, and creates nothing in advance.
        [Test]
        public void ConstructionValidatesItsArgumentsAndCreatesNothing()
        {
            var created = 0;
            Assert.Throws<ArgumentNullException>(() => new ObjectPool<Item>(null, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ObjectPool<Item>(() => new Item(), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ObjectPool<Item>(() => new Item(), -1));

            var pool = new ObjectPool<Item>(() => { created++; return new Item(); }, 3);
            Assert.That(pool.Capacity, Is.EqualTo(3));
            Assert.That(pool.Count, Is.Zero);
            Assert.That(pool.IsDisposed, Is.False);
            Assert.That(created, Is.Zero);
        }

        // O2: Kept objects come first, and the create function runs only when nothing is kept.
        [Test]
        public void RentCreatesOnlyWhenNothingIsKept()
        {
            var created = new List<Item>();
            var pool = new ObjectPool<Item>(() => { created.Add(new Item()); return created.Last(); }, 2);

            var first = pool.Rent();
            var second = pool.Rent();
            Assert.That(created.Count, Is.EqualTo(2));
            Assert.That(second, Is.Not.SameAs(first));

            pool.Return(first);
            pool.Return(second);
            Assert.That(pool.Count, Is.EqualTo(2));

            var again = new[] { pool.Rent(), pool.Rent() };
            Assert.That(created.Count, Is.EqualTo(2));
            Assert.That(again.Any(item => ReferenceEquals(item, first)), Is.True);
            Assert.That(again.Any(item => ReferenceEquals(item, second)), Is.True);
            Assert.That(pool.Count, Is.Zero);

            Assert.That(pool.Rent(), Is.SameAs(created[2]));
        }

        // O2: A failing create function reaches the renter and leaves the pool usable.
        [Test]
        public void CreateFailuresReachTheRenterAndLeaveThePoolUsable()
        {
            var failure = new ApplicationException("create");
            Func<Item> create = () => null;
            var pool = new ObjectPool<Item>(() => create(), 1);

            Assert.Throws<InvalidOperationException>(() => pool.Rent());
            create = () => throw failure;
            Assert.That(Assert.Throws<ApplicationException>(() => pool.Rent()), Is.SameAs(failure));

            create = () => new Item();
            pool.Return(pool.Rent());
            Assert.That(pool.Count, Is.EqualTo(1));
        }

        // Return
        // O3: An object is cleared when it comes back, so a kept object holds on to nothing.
        [Test]
        public void ReturnResetsOnceBeforeTheObjectIsKept()
        {
            var pool = new ObjectPool<Item>(() => new Item(), 1);
            var item = pool.Rent();
            var keptDuringReset = -1;
            item.Value = new object();
            item.Resetting = () => keptDuringReset = pool.Count;

            pool.Return(item);
            Assert.That(item.Resets, Is.EqualTo(1));
            Assert.That(item.Value, Is.Null);
            Assert.That(keptDuringReset, Is.Zero);

            Assert.That(pool.Rent(), Is.SameAs(item));
            Assert.That(item.Resets, Is.EqualTo(1));
            Assert.Throws<ArgumentNullException>(() => pool.Return(null));
        }

        // O4: Only the number of kept objects is limited. The rest are cleared and discarded.
        [Test]
        public void ReturnDiscardsWhatDoesNotFit()
        {
            var pool = new ObjectPool<DisposableItem>(() => new DisposableItem(), 2);
            var items = Enumerable.Range(0, 4).Select(_ => pool.Rent()).ToArray();
            foreach (var item in items) pool.Return(item);

            Assert.That(pool.Count, Is.EqualTo(2));
            Assert.That(items.Select(item => item.Resets), Is.All.EqualTo(1));
            Assert.That(items.Select(item => item.Disposals), Is.EqualTo(new[] { 0, 0, 1, 1 }));

            var again = new[] { pool.Rent(), pool.Rent() };
            Assert.That(again.Select(item => item.Disposals), Is.All.Zero);
        }

        // O5: One instance is never lent to two renters, and equal instances are not mistaken for each other.
        [Test]
        public void ReturnRejectsAnObjectThatIsAlreadyKept()
        {
            var pool = new ObjectPool<Item>(() => new Item(), 3);
            var first = pool.Rent();
            var second = pool.Rent();
            Assert.That(first, Is.EqualTo(second));

            pool.Return(first);
            pool.Return(second);
            Assert.Throws<InvalidOperationException>(() => pool.Return(first));
            Assert.Throws<InvalidOperationException>(() => pool.Return(second));
            Assert.That(pool.Count, Is.EqualTo(2));
            Assert.That(first.Resets + second.Resets, Is.EqualTo(2));

            // Once lent again, the object may be returned again.
            pool.Return(pool.Rent());
            Assert.That(pool.Count, Is.EqualTo(2));
        }

        // O6: An object that could not be cleared is discarded, and the caller receives the failure.
        [Test]
        public void ResetFailureDiscardsTheObject()
        {
            var failure = new ApplicationException("reset");
            var pool = new ObjectPool<DisposableItem>(() => new DisposableItem(), 2);
            var item = pool.Rent();
            item.Resetting = () => throw failure;

            Assert.That(Assert.Throws<ApplicationException>(() => pool.Return(item)), Is.SameAs(failure));
            Assert.That(pool.Count, Is.Zero);
            Assert.That(item.Disposals, Is.EqualTo(1));
            Assert.That(pool.Rent(), Is.Not.SameAs(item));
        }

        // O6: Neither of two failures hides the other, with or without a handler.
        [TestCase(false)]
        [TestCase(true)]
        public void ResetAndDisposalFailuresAreBothPreserved(bool handled)
        {
            var failure = new ApplicationException("reset");
            var cleanupFailure = new ApplicationException("dispose");
            var reports = new List<Exception>();
            if (handled) ExceptionHandler.SetHandler(reports.Add);

            var pool = new ObjectPool<DisposableItem>(() => new DisposableItem(), 1);
            var item = pool.Rent();
            item.Resetting = () => throw failure;
            item.Disposing = () => throw cleanupFailure;

            if (handled)
            {
                Assert.That(Assert.Throws<ApplicationException>(() => pool.Return(item)), Is.SameAs(failure));
                Assert.That(reports, Is.EqualTo(new[] { cleanupFailure }));
            }
            else
            {
                var error = Assert.Throws<AggregateException>(() => pool.Return(item));
                Assert.That(error.InnerExceptions, Is.EqualTo(new[] { failure, cleanupFailure }));
            }

            Assert.That(pool.Count, Is.Zero);
        }

        // O7: Clearing an object may use the same pool, so whether it fits is decided afterwards.
        [Test]
        public void ResetMayUseThePool()
        {
            var pool = new ObjectPool<DisposableItem>(() => new DisposableItem(), 1);
            var outer = pool.Rent();
            var inner = pool.Rent();
            outer.Resetting = () => pool.Return(inner);

            pool.Return(outer);
            Assert.That(pool.Count, Is.EqualTo(1));
            Assert.That(outer.Disposals, Is.EqualTo(1));
            Assert.That(inner.Disposals, Is.Zero);

            var last = pool.Rent();
            Assert.That(last, Is.SameAs(inner));
            last.Resetting = () => pool.Dispose();
            pool.Return(last);
            Assert.That(pool.Count, Is.Zero);
            Assert.That(last.Disposals, Is.EqualTo(1));
        }

        // Disposal
        // O8: Disposal discards the kept objects once. Objects that come back later are discarded too.
        [Test]
        public void DisposalEndsRentalAndDiscardsEveryObject()
        {
            var pool = new ObjectPool<DisposableItem>(() => new DisposableItem(), 3);
            var kept = new[] { pool.Rent(), pool.Rent() };
            var lent = pool.Rent();
            foreach (var item in kept) pool.Return(item);

            pool.Dispose();
            pool.Dispose();
            Assert.That(pool.IsDisposed, Is.True);
            Assert.That(pool.Count, Is.Zero);
            Assert.That(kept.Select(item => item.Disposals), Is.All.EqualTo(1));
            Assert.That(lent.Disposals, Is.Zero);
            Assert.Throws<ObjectDisposedException>(() => pool.Rent());

            pool.Return(lent);
            Assert.That(pool.Count, Is.Zero);
            Assert.That(lent.Resets, Is.EqualTo(1));
            Assert.That(lent.Disposals, Is.EqualTo(1));
        }

        // O9: A handled failure does not keep the others from being disposed. An unhandled one ends the calls,
        // but the pool still lets go of every object.
        [TestCase(false)]
        [TestCase(true)]
        public void DisposalFailuresFollowTheExceptionPolicy(bool handled)
        {
            var failure = new ApplicationException("dispose");
            var reports = new List<Exception>();
            if (handled) ExceptionHandler.SetHandler(reports.Add);

            var pool = new ObjectPool<DisposableItem>(() => new DisposableItem(), 3);
            var items = Enumerable.Range(0, 3).Select(_ => pool.Rent()).ToArray();
            foreach (var item in items) pool.Return(item);
            items[0].Disposing = () => throw failure;

            if (handled)
            {
                pool.Dispose();
                Assert.That(reports, Is.EqualTo(new[] { failure }));
                Assert.That(items.Select(item => item.Disposals), Is.All.EqualTo(1));
            }
            else
            {
                Assert.That(Assert.Throws<ApplicationException>(() => pool.Dispose()), Is.SameAs(failure));
            }

            Assert.That(pool.IsDisposed, Is.True);
            Assert.That(pool.Count, Is.Zero);
        }

        // O9: An object may call the pool while it is being disposed.
        [Test]
        public void ObjectsMayCallThePoolDuringItsDisposal()
        {
            var pool = new ObjectPool<DisposableItem>(() => new DisposableItem(), 2);
            var items = new[] { pool.Rent(), pool.Rent() };
            var lent = pool.Rent();
            foreach (var item in items) pool.Return(item);

            items[0].Disposing = () =>
            {
                Assert.Throws<ObjectDisposedException>(() => pool.Rent());
                pool.Return(lent);
                pool.Dispose();
            };

            pool.Dispose();
            Assert.That(items.Select(item => item.Disposals), Is.All.EqualTo(1));
            Assert.That(lent.Disposals, Is.EqualTo(1));
        }

        // Memory
        // O10: Once the objects exist, renting and returning them allocates nothing.
        [Test]
        public void RepeatedRentalAllocatesNoManagedMemory()
        {
            var pool = new ObjectPool<Item>(() => new Item(), 4);
            RentAndReturn(pool, 2000);

            var before = GC.GetAllocatedBytesForCurrentThread();
            RentAndReturn(pool, 10000);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.Zero);
            TestContext.WriteLine($"Repeated rental: allocated={allocated} bytes.");
        }

        // Warm and measure the same loop separately from test assertions.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RentAndReturn(ObjectPool<Item> pool, int repetitions)
        {
            for (var i = 0; i < repetitions; i++)
            {
                var first = pool.Rent();
                var second = pool.Rent();
                pool.Return(first);
                pool.Return(second);
            }
        }
    }
}
