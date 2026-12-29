using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BlackThunder.UniEngine.Core
{
    public class PropertyBag : IDictionary<object, object>
    {
        // Front
        public int Count => _properties.Count;
        public bool HasValue => Count > 0;

        public object this[object key]
        {
            get => Get(key);
            set => _properties[key] = value;
        }

        // Property
        ICollection<object> IDictionary<object, object>.Keys => _properties.Keys;
        ICollection<object> IDictionary<object, object>.Values => new ValueCollection(this);
        bool ICollection<KeyValuePair<object, object>>.IsReadOnly { get; } = false;

        // Internal
        // Values of value types that came in by 'Set' are in cells here.
        private readonly Dictionary<object, object> _properties = new();

        // Keeps a value without boxing it, and takes the next one of the same type as well.
        private abstract class Cell
        {
            public abstract object Boxed { get; }
        }

        private class Cell<T> : Cell
        {
            public T Value;

            public override object Boxed => Value;


            public Cell(T value) => Value = value;
        }

        private class ValueCollection : ICollection<object>
        {
            public int Count => _bag.Count;
            public bool IsReadOnly => true;

            private readonly PropertyBag _bag;


            public ValueCollection(PropertyBag bag) => _bag = bag;

            public bool Contains(object item) => this.Any(value => Equals(value, item));

            public void CopyTo(object[] array, int arrayIndex) =>
                _bag._properties.Values.Select(Unwrap).ToArray().CopyTo(array, arrayIndex);

            public IEnumerator<object> GetEnumerator() => _bag._properties.Values.Select(Unwrap).GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public void Add(object item) => throw CreateReadOnlyException();
            public bool Remove(object item) => throw CreateReadOnlyException();
            public void Clear() => throw CreateReadOnlyException();

            private Exception CreateReadOnlyException() =>
                new NotSupportedException("The values can only be changed through the PropertyBag.");
        }


        // Content
        public PropertyBag() { }
        public PropertyBag(object key, object value) => Add(key, value);

        public T Add<T>(T key) => Add(key, key);
        public T Add<T>(object key, T property)
        {
            if (_properties.ContainsKey(key))
                throw new ArgumentException(Ctx($"The same key already exists. Key: {key}"));

            _properties[key] = property;
            return property;
        }
        void IDictionary<object, object>.Add(object key, object property) =>
            Add(key, property);
        void ICollection<KeyValuePair<object, object>>.Add(KeyValuePair<object, object> item) =>
            Add(item.Key, item.Value);

        /// <summary>
        /// Adds a value, or replaces the one with the same key. Replacing a value of a value type by another one of the
        /// same type allocates no memory, which the indexer cannot do because it takes objects.
        /// </summary>
        public void Set<T>(object key, T property)
        {
            if (!typeof(T).IsValueType) _properties[key] = property;
            else if (_properties.TryGetValue(key, out var stored) && stored is Cell<T> cell) cell.Value = property;
            else _properties[key] = new Cell<T>(property);
        }

        public T Get<T>(object key) => TryGet(key, out T value)
            ? value
            : throw new KeyNotFoundException(Ctx($"No properties were found for the key you entered. Key: {key}"));
        public object Get(object key) => TryGet(key, out var value)
            ? value
            : throw new KeyNotFoundException(Ctx($"No properties were found for the key you entered. Key: {key}"));

        public bool TryGet<T>(object key, out T value)
        {
            if (!_properties.TryGetValue(key, out var stored))
            {
                value = default;
                return false;
            }

            if (typeof(T).IsValueType && stored is Cell<T> cell)
            {
                value = cell.Value;
                return true;
            }

            var targetValue = Unwrap(stored);
            if (targetValue == null && default(T) is null)
            {
                value = default;
                return true;
            }

            if (targetValue is not T)
                throw new InvalidCastException(
                    Ctx(
                        $"The stored value '{targetValue?.ToString() ?? "null"}' has type '{targetValue?.GetType().FullName ?? "null"}', "
                        + $"which does not match the expected type '{typeof(T).FullName}'."));

            value = (T)targetValue;
            return true;
        }
        public bool TryGet(object key, out object value)
        {
            var isFound = _properties.TryGetValue(key, out var stored);
            value = Unwrap(stored);

            return isFound;
        }
        bool IDictionary<object, object>.TryGetValue(object key, out object value) => TryGet(key, out value);

        public bool Remove(object key) =>
            _properties.Remove(key);
        bool IDictionary<object, object>.Remove(object key) =>
            Remove(key);
        bool ICollection<KeyValuePair<object, object>>.Remove(KeyValuePair<object, object> item) =>
            Contains(item) && _properties.Remove(item.Key);

        public T GetAndRemove<T>(object key)
        {
            if (!TryGet(key, out T value))
                throw new KeyNotFoundException(Ctx($"No properties were found for the key you entered. Key: {key}"));

            _properties.Remove(key);
            return value;
        }
        public object GetAndRemove(object key)
        {
            if (!TryGet(key, out var value))
                throw new KeyNotFoundException(Ctx($"No properties were found for the key you entered. Key: {key}"));

            _properties.Remove(key);
            return value;
        }

        public void Clear() => _properties.Clear();

        public bool ContainsKey(object key) =>
            _properties.ContainsKey(key);
        bool ICollection<KeyValuePair<object, object>>.Contains(KeyValuePair<object, object> item) => Contains(item);
        private bool Contains(KeyValuePair<object, object> item) =>
            TryGet(item.Key, out var value) && Equals(value, item.Value);

        public static implicit operator bool(PropertyBag p) => p?.HasValue ?? false;
        public override string ToString()
        {
            if (Count == 0) return "Empty PropertyBag";

            var sb = new StringBuilder();
            var i = 0;
            sb.AppendLine($"PropertyBag [{_properties.Count}]");

            foreach (var property in GetProperties())
                sb.AppendLine($"({i++}) {property.Key.ToString()}: {property.Value?.ToString() ?? "null"}");

            return sb.ToString();
        }

        void ICollection<KeyValuePair<object, object>>.CopyTo(KeyValuePair<object, object>[] array, int arrayIndex)
        {
            if (array == null)
                throw new ArgumentNullException(nameof(array), Ctx("The target array cannot be null."));

            if (arrayIndex < 0)
                throw new ArgumentOutOfRangeException(nameof(arrayIndex), Ctx("The array index cannot be negative."));

            if (array.Length - arrayIndex < Count)
                throw new ArgumentException(Ctx("The target array is not large enough to hold the items."));

            var i = arrayIndex;
            foreach (var kvp in GetProperties())
            {
                array[i++] = kvp;
            }
        }

        IEnumerator<KeyValuePair<object, object>> IEnumerable<KeyValuePair<object, object>>.GetEnumerator() =>
            GetProperties().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() =>
            GetProperties().GetEnumerator();
        private IEnumerable<KeyValuePair<object, object>> GetProperties() =>
            _properties.Select(property => new KeyValuePair<object, object>(property.Key, Unwrap(property.Value)));

        private static object Unwrap(object stored) => stored is Cell cell ? cell.Boxed : stored;

        private string Ctx(string message) => $"[{nameof(PropertyBag)}] {message}";
    }
}
