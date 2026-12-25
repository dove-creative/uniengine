using System.Collections.Generic;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.Samples
{
    public static class CoreObjectsSnippet
    {
        // Content
        public static void Enumerate()
        {
            var countdown = new Countdown(3);
            var values = new List<int>();

            // foreach uses the struct enumerator directly, so the enumeration itself does not box.
            // The first MoveNext begins the enumeration, and reaching the end ends it.
            foreach (var value in countdown)
                values.Add(value);
            // values = 3, 2, 1

            // Leaving the loop early still ends the enumeration, because foreach disposes the enumerator.
            foreach (var value in countdown)
            {
                if (value == 3) break;
            }
        }

        public static void Reuse()
        {
            // The function runs only when the pool keeps no buffer. Settings shared by all buffers belong here.
            var pool = new ObjectPool<PathBuffer>(() => new PathBuffer(maxDepth: 64), capacity: 8);

            var buffer = pool.Rent();
            try
            {
                // Values of this use are set after renting.
                buffer.Start = 3;
                buffer.Cells.Add(4);
            }
            finally
            {
                // Returning resets the buffer, so the pool keeps nothing of this use.
                pool.Return(buffer);
            }

            var again = pool.Rent();
            // again is the same buffer: Start = 0, Cells is empty, and Cells still has room for 64 cells.
            pool.Return(again);
        }

        /// <summary>
        /// Counts down from a start value; each enumeration keeps its own cursor.
        /// </summary>
        private class Countdown : IEnumerationSource<int>
        {
            // Internal
            private readonly int _start;
            private readonly Dictionary<long, int> _cursors = new();
            private long _lastEnumerationId;


            // Content
            public Countdown(int start) => _start = start;

            public ValueEnumerator<int> GetEnumerator() => new(this);

            long IEnumerationSource<int>.BeginEnumeration()
            {
                var enumerationId = ++_lastEnumerationId;
                _cursors.Add(enumerationId, _start);
                return enumerationId;
            }

            bool IEnumerationSource<int>.TryMoveNext(long enumerationId, out int current)
            {
                if (!_cursors.TryGetValue(enumerationId, out current) || current <= 0)
                {
                    current = default;
                    return false;
                }

                _cursors[enumerationId] = current - 1;
                return true;
            }

            void IEnumerationSource<int>.EndEnumeration(long enumerationId) => _cursors.Remove(enumerationId);
        }

        /// <summary>
        /// Holds one search for a path. Its list is worth keeping, because every search fills it again.
        /// </summary>
        private class PathBuffer : IReusable
        {
            public int Start { get; set; }
            public List<int> Cells { get; }

            public PathBuffer(int maxDepth) => Cells = new List<int>(maxDepth);

            public void Reset()
            {
                Start = 0;
                Cells.Clear();
            }
        }
    }
}
