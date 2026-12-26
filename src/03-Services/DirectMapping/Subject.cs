using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// A group of Streams, which can pick one of them for each place. Either all of them have a weight or none.
    /// </summary>
    public abstract class Subject<T> : IDisposable
    {
        // Front
        public IReadOnlyList<Stream<T>> Streams => _entries.Select(entry => entry.Stream).ToArray();
        public bool HasWeights => _entries.Count > 0 && _entries[0].Weight.HasValue;
        /// <summary>
        /// The same Seed picks the same again when the Streams are added in the same order. Two groups with the same
        /// one pick alike.
        /// </summary>
        public int Seed { get; }

        // Property
        public bool IsDisposed => Node.IsDisposed;

        // Internal
        private protected abstract StreamNode Node { get; }
        private readonly List<Entry> _entries = new();
        private int _nextId;

        private class Entry
        {
            public Stream<T> Stream;
            // Belongs to this entry alone, so that the others keep their places when one comes or goes.
            public int Id;
            public float? Weight;
        }


        // Content --------------------
        // Construction
        // Without a seed, each group gets another one.
        private protected Subject(int? seed) => Seed = seed ?? Guid.NewGuid().GetHashCode();

        // Streams
        public void Add(Stream<T> stream) => Add(stream, null);
        /// <summary>
        /// The weights are compared with each other, so they need no certain sum. Zero is never picked.
        /// </summary>
        public void Add(Stream<T> stream, float weight) => Add(stream, (float?)CheckWeight(weight));
        private void Add(Stream<T> stream, float? weight)
        {
            Node.ThrowIfDisposed();
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (_entries.Any(each => each.Stream == stream))
                throw new ArgumentException("The group has the stream already.", nameof(stream));
            if (_entries.Count > 0 && HasWeights != weight.HasValue)
                throw new InvalidOperationException("Either all streams of a group have a weight or none.");

            var entry = new Entry { Stream = stream, Id = _nextId, Weight = weight };
            stream.Node.Attach(Node, () => _entries.Remove(entry));
            _nextId++;
            _entries.Add(entry);
            Node.Notify();
        }

        /// <summary>
        /// Null when the streams have no weights.
        /// </summary>
        public float? GetWeight(Stream<T> stream) => Find(stream).Weight;

        public void SetWeight(Stream<T> stream, float weight)
        {
            Node.ThrowIfDisposed();
            CheckWeight(weight);
            var entry = Find(stream);
            if (!entry.Weight.HasValue)
                throw new InvalidOperationException("Either all streams of a group have a weight or none.");
            if (entry.Weight == weight) return;

            entry.Weight = weight;
            Node.Notify();
        }

        public void Remove(Stream<T> stream)
        {
            Node.ThrowIfDisposed();
            _entries.Remove(Find(stream));
            stream.Node.Detach(Node);
            Node.Notify();
        }

        private Entry Find(Stream<T> stream) =>
            _entries.Find(each => each.Stream == stream)
            ?? throw new ArgumentException("The group does not have the stream.", nameof(stream));

        private float CheckWeight(float weight) =>
            weight >= 0f && !float.IsInfinity(weight)
                ? weight
                : throw new ArgumentOutOfRangeException(nameof(weight), weight, null);

        // Picking
        // Each stream draws a time for the place that is shorter the heavier it is, and the first one wins. The time
        // depends on nothing else in the group, so a place only changes when its own stream loses or another one gets
        // ahead of it.
        private protected Stream<T> Pick(int number)
        {
            Stream<T> first = null;
            var shortest = double.PositiveInfinity;
            foreach (var entry in _entries)
            {
                var weight = entry.Weight ?? 1f;
                if (weight == 0f) continue;

                var time = -Math.Log(Draw(entry.Id, number)) / weight;
                if (first == null || time < shortest) (first, shortest) = (entry.Stream, time);
            }

            return first;
        }

        // Above 0 and up to 1, evenly.
        private double Draw(int id, int number)
        {
            var hash = Mix(Mix(Mix((uint)Seed) ^ (uint)id) ^ (uint)number);
            return ((hash >> 11) + 1) / (double)(1UL << 53);

            // One step of SplitMix64, which spreads numbers that lie side by side.
            static ulong Mix(ulong value)
            {
                unchecked
                {
                    value += 0x9E3779B97F4A7C15UL;
                    value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
                    value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
                    return value ^ (value >> 31);
                }
            }
        }

        // Disposal
        public virtual void Dispose()
        {
            foreach (var entry in _entries) entry.Stream.Node.Detach(Node);
            _entries.Clear();
            Node.Dispose();
        }
    }
}
