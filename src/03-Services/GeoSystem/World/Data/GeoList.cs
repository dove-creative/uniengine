using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// A list that never changes. Two of them are equal when they have equal items in the same order.
    /// </summary>
    public readonly struct GeoList<T> : IReadOnlyList<T>, IEquatable<GeoList<T>>
    {
        // Front
        public int Count => Items.Length;
        public T this[int index] => Items[index];

        // Internal
        private T[] Items => _items ?? Array.Empty<T>();
        private readonly T[] _items;


        // Content
        public GeoList(IEnumerable<T> items) =>
            _items = items?.ToArray() ?? throw new ArgumentNullException(nameof(items));
        public static implicit operator GeoList<T>(T[] items) => new(items);
        public static implicit operator GeoList<T>(List<T> items) => new(items);

        public ReadOnlySpan<T> AsSpan() => Items;

        public bool Equals(GeoList<T> other)
        {
            if (ReferenceEquals(Items, other.Items)) return true;
            if (Count != other.Count) return false;

            var comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < Items.Length; i++)
                if (!comparer.Equals(Items[i], other.Items[i])) return false;

            return true;
        }
        public override bool Equals(object obj) => obj is GeoList<T> other && Equals(other);
        public override int GetHashCode() => Count == 0 ? 0 : HashCode.Combine(Count, Items[0], Items[Count - 1]);
        public static bool operator ==(GeoList<T> left, GeoList<T> right) => left.Equals(right);
        public static bool operator !=(GeoList<T> left, GeoList<T> right) => !left.Equals(right);

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Items).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public static class GeoList
    {
        /// <summary>
        /// Makes a list of named items. Their order means nothing, so they are put in the order of their names.
        /// </summary>
        public static GeoList<(string Name, T Value)> OfNamed<T>(IEnumerable<KeyValuePair<string, T>> items) =>
            items.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => (item.Key, item.Value)).ToArray();

        public static bool TryGet<T>(this GeoList<(string Name, T Value)> items, string name, out T value)
        {
            foreach (var each in items.AsSpan())
            {
                if (each.Name != name) continue;
                value = each.Value;
                return true;
            }

            value = default;
            return false;
        }
    }
}
