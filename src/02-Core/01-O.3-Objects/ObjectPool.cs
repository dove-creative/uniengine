using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Infrastructure;

namespace BlackThunder.UniEngine.Core
{
    /// <summary>
    /// Keeps objects whose use is over and lends them again.
    /// </summary>
    /// <remarks>
    /// Lent objects are not tracked: whoever rents an object returns it and then drops the reference.
    /// Concurrent access is not supported, so give each thread its own pool.
    /// </remarks>
    public class ObjectPool<T> : IDisposable where T : class, IReusable
    {
        // Front
        /// <summary>
        /// Limits how many returned objects are kept. The number of lent objects is not limited.
        /// </summary>
        public int Capacity { get; }
        /// <summary>
        /// Counts the returned objects that wait for the next rental.
        /// </summary>
        public int Count => _items.Count;
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly Func<T> _create;
        private readonly List<T> _items = new();


        // Content
        public ObjectPool(Func<T> create, int capacity)
        {
            _create = create ?? throw new ArgumentNullException(nameof(create));
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));

            Capacity = capacity;
        }

        /// <summary>
        /// Lends a kept object, or a new one when nothing is kept.
        /// </summary>
        public T Rent()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);

            if (_items.Count == 0)
                return _create() ?? throw new InvalidOperationException("The create function returned null.");

            var item = _items[_items.Count - 1];
            _items.RemoveAt(_items.Count - 1);
            return item;
        }

        /// <summary>
        /// Resets the object, then keeps it or discards it when the pool is full or disposed.
        /// </summary>
        public void Return(T item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));

            // Equality may be overridden, so only the same instance counts as already returned.
            foreach (var kept in _items)
            {
                if (ReferenceEquals(kept, item))
                    throw new InvalidOperationException("This object has already been returned to the pool.");
            }

            try
            {
                item.Reset();
            }
            catch (Exception failure)
            {
                try { Discard(item); }
                catch (Exception cleanupFailure) { throw new AggregateException(failure, cleanupFailure); }

                throw;
            }

            if (IsDisposed || _items.Count >= Capacity) Discard(item);
            else _items.Add(item);
        }

        private void Discard(T item)
        {
            if (item is not IDisposable disposable) return;

            try
            {
                disposable.Dispose();
            }
            catch (Exception exception)
            {
                ExceptionHandler.Report(exception);
            }
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            try
            {
                foreach (var item in _items) Discard(item);
            }
            finally
            {
                _items.Clear();
            }
        }
    }
}
