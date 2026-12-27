using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Has something else for each level, where 0 is the nearest one. Levels may be left out: a request for one that is
    /// not there gets the next one that is nearer, or the nearest of all when there is none.
    /// </summary>
    public abstract class LodProvider<T> : Provider
    {
        // Front
        /// <summary>
        /// From the nearest level to the farthest one.
        /// </summary>
        public IReadOnlyList<Stream<T>> Streams => _streams.Values.ToArray();

        // Internal
        private readonly SortedList<int, Stream<T>> _streams = new();


        // Content --------------------
        // Construction
        private protected LodProvider(DirectMappingSpace space, Guid? id, string name, string file)
            : base(space, id, name, file) { }

        // Streams
        /// <summary>
        /// Each level has one stream. The other levels keep their numbers when one comes or goes.
        /// </summary>
        public void Add(Stream<T> stream, int level)
        {
            Node.ThrowIfDisposed();
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (level < 0) throw new ArgumentOutOfRangeException(nameof(level), level, null);
            if (_streams.ContainsKey(level))
                throw new ArgumentException($"There is a stream for level {level} already.", nameof(level));
            if (_streams.ContainsValue(stream))
                throw new ArgumentException("The stream is there for another level already.", nameof(stream));

            stream.Node.Attach(Node, () => _streams.Remove(level));
            _streams.Add(level, stream);
            Node.Notify();
        }

        public int GetLevel(Stream<T> stream)
        {
            var index = _streams.IndexOfValue(stream);
            if (index < 0) throw new ArgumentException("There is no level with the stream.", nameof(stream));

            return _streams.Keys[index];
        }

        public void Remove(Stream<T> stream)
        {
            Node.ThrowIfDisposed();
            _streams.Remove(GetLevel(stream));
            stream.Node.Detach(Node);
            Node.Notify();
        }

        // Begins anew with nothing in it.
        internal void Restart()
        {
            Leave();
            Node.Notify();
        }

        // Picking
        // What is below hears of the level that was picked and not of the one that was asked for. So a model never gets
        // the texture for a level that it does not have.
        private protected T PickLevel(StreamRequest request)
        {
            if (_streams.Count == 0) return default;

            var index = _streams.Count - 1;
            while (index > 0 && _streams.Keys[index] > request.Level) index--;

            return _streams.Values[index].Get(request.At(_streams.Keys[index]));
        }

        // Disposal
        public override void Dispose()
        {
            Leave();
            base.Dispose();
        }

        private void Leave()
        {
            foreach (var stream in _streams.Values) stream.Node.Detach(Node);
            _streams.Clear();
        }
    }
}
