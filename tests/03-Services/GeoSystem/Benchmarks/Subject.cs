using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Benchmarks
{
    /// <summary>
    /// One way to keep a network and to move the Tracers on it.
    /// </summary>
    internal abstract class Subject : IDisposable
    {
        public abstract void Build(GridNetwork network);

        /// <summary>
        /// Moves every Tracer by the same distance, which leaves each one with its new pose.
        /// </summary>
        public abstract void Move();
        protected const float MoveDistance = 0.2f;

        /// <summary>
        /// Reads the pose of every Tracer. The sum of the positions is the same for all subjects that did the same.
        /// </summary>
        public abstract double Read();

        /// <summary>
        /// Bytes outside the managed heap.
        /// </summary>
        public virtual long NativeMemory => 0L;

        /// <summary>
        /// Operations that not every subject has.
        /// </summary>
        public virtual IEnumerable<(string Name, Action Run)> Others => Array.Empty<(string, Action)>();

        public abstract void Dispose();
    }
}
