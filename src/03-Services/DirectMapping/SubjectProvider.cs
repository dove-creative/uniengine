using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// A group of Streams, which can pick one of them for each place. Either all of them have a weight or none.
    /// </summary>
    public abstract class SubjectProvider<T> : Provider
    {
        // Front
        public IReadOnlyList<Stream<T>> Streams => _entries.Select(entry => entry.Stream).ToArray();
        public bool HasWeights => _entries.Count > 0 && _entries[0].Weight.HasValue;
        /// <summary>
        /// The same Seed picks the same from the same providers, on every computer and in whatever order they were
        /// added. Another one shuffles the places.
        /// </summary>
        public int Seed { get; private set; }

        // Internal
        private readonly List<Entry> _entries = new();

        private class Entry
        {
            public Stream<T> Stream;
            // The id that the provider had when it was added. The picks go by it, so they stay when the id is renewed.
            public Guid Key;
            // Comes from the Seed and the Key alone, so that the others keep their places when one comes or goes.
            public ulong Hash;
            public float? Weight;
        }


        // Content --------------------
        // Construction
        // Without a seed, each group gets another one.
        private protected SubjectProvider(DirectMappingSpace space, int? seed, Guid? id, string name, string file)
            : base(space, id, name, file) => Seed = seed ?? Guid.NewGuid().GetHashCode();

        // Streams
        public void Add(Stream<T> stream) => Add(stream, null, null);
        /// <summary>
        /// The weights are compared with each other, so they need no certain sum. Zero is never picked.
        /// </summary>
        public void Add(Stream<T> stream, float weight) => Add(stream, weight, null);
        internal void Add(Stream<T> stream, float? weight, Guid? key)
        {
            Node.ThrowIfDisposed();
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (weight.HasValue) CheckWeight(weight.Value);
            if (_entries.Any(each => each.Stream == stream))
                throw new ArgumentException("The group has the stream already.", nameof(stream));
            // Two with the same one would always want the same places.
            if (key.HasValue && HasKey(key.Value))
                throw new ArgumentException("The group has a stream with this key already.", nameof(key));
            if (_entries.Count > 0 && HasWeights != weight.HasValue)
                throw new InvalidOperationException("Either all streams of a group have a weight or none.");

            // One whose id was renewed may still have this one as its key.
            var id = stream.Provider.Id;
            var own = key ?? (HasKey(id) ? Guid.NewGuid() : id);
            var entry = new Entry { Stream = stream, Key = own, Hash = GetHash(own), Weight = weight };
            stream.Node.Attach(Node, () => _entries.Remove(entry));
            _entries.Add(entry);
            Node.Notify();

            bool HasKey(Guid other) => _entries.Any(each => each.Key == other);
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

        // Begins anew with nothing in it.
        internal void Restart(int seed)
        {
            Leave();
            Seed = seed;
            Node.Notify();
        }

        private Entry Find(Stream<T> stream) =>
            _entries.Find(each => each.Stream == stream)
            ?? throw new ArgumentException("The group does not have the stream.", nameof(stream));

        internal Guid GetKey(Stream<T> stream) => Find(stream).Key;

        private void CheckWeight(float weight)
        {
            if (!(weight >= 0f) || float.IsInfinity(weight))
                throw new ArgumentOutOfRangeException(nameof(weight), weight, null);
        }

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

                var time = -Math.Log(Draw(entry.Hash, number)) / weight;
                if (first == null || time < shortest) (first, shortest) = (entry.Stream, time);
            }

            return first;
        }

        // Above 0 and up to 1, evenly.
        private double Draw(ulong hash, int number) =>
            ((Mix(hash ^ (uint)number) >> 11) + 1) / (double)(1UL << 53);

        // Reads the key in the same order of bytes everywhere.
        private ulong GetHash(Guid key)
        {
            Span<byte> bytes = stackalloc byte[16];
            key.TryWriteBytes(bytes);
            var first = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
            var second = BinaryPrimitives.ReadUInt64LittleEndian(bytes.Slice(8));

            return Mix(Mix(Mix((uint)Seed) ^ first) ^ second);
        }

        // One step of SplitMix64, which spreads numbers that lie side by side.
        private ulong Mix(ulong value)
        {
            unchecked
            {
                value += 0x9E3779B97F4A7C15UL;
                value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
                return value ^ (value >> 31);
            }
        }

        // Disposal
        public override void Dispose()
        {
            Leave();
            base.Dispose();
        }

        private void Leave()
        {
            foreach (var entry in _entries) entry.Stream.Node.Detach(Node);
            _entries.Clear();
        }
    }
}
