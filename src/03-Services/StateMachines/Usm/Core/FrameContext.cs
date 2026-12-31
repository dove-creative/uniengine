using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm.Core
{
    /// <summary>
    /// The input, the records, and the path of one call from outside. Rent one, and dispose it after its last use:
    /// the next call may already use it from then on.
    /// </summary>
    public class FrameContext : IFrameContext, IReusable, IDisposable
    {
        // Front
        public string Id { get; private set; }
        public object Payload { get; set; }
        public IReadOnlyList<ExecutionReport> Reports { get; }
        /// <summary>
        /// The children that this call has visited.
        /// </summary>
        public IReadOnlyList<FrameContext> Nexts { get; }
        /// <summary>
        /// The children that the next update still has to enter, one for each layer below the updated node.
        /// </summary>
        public IReadOnlyList<PathStep> Path { get; }
        public int UpdateCount => _call.UpdateCount;
        public int MaxNodeUpdates => _call.MaxNodeUpdates;
        IReadOnlyList<IFrameContext> IFrameContext.Nexts => Nexts;

        // Internal
        private const int DefaultMaxNodeUpdates = 1024;
        // Calls that overlap on a thread rent one context each, so few are ever kept.
        private const int MaxKeptFrames = 8;
        // A pool does not support concurrent access, and trees may be updated on different threads.
        [ThreadStatic] private static ObjectPool<FrameContext> _frames;
        private static ObjectPool<FrameContext> Frames =>
            _frames ??= new ObjectPool<FrameContext>(() => new FrameContext(new CallState(), true), MaxKeptFrames);
        // The node that runs with this context.
        internal Node Node { get; private set; }
        // The parent that has given this context to one of its children. Null when the host has made it.
        internal Node Caller { get; private set; }
        private readonly List<ExecutionReport> _reports = new();
        private readonly List<FrameContext> _nexts = new();
        private readonly List<PathStep> _path = new();
        // The step that has been taken from the path, until the child gets it.
        private PathStep? _taken;
        // Whether the path has led to the node, so its work is injected instead of started.
        private bool _isInjected;
        private readonly CallState _call;
        private readonly bool _isRoot;

        // Shared by the root context and the contexts below it. Any node can take any spare context,
        // so a tree of contexts never keeps more of them than its largest call needed.
        private class CallState
        {
            public bool IsRented;
            public int UpdateCount;
            public int MaxNodeUpdates;
            public int RunningNodes;
            public Stack<FrameContext> Spares;
        }


        // Content --------------------
        // Construction
        private FrameContext(CallState call, bool isRoot)
        {
            _call = call;
            _isRoot = isRoot;
            Reports = _reports.AsReadOnly();
            Nexts = _nexts.AsReadOnly();
            Path = _path.AsReadOnly();
        }

        /// <summary>
        /// Lends a context for a call. Its records can be read until it is disposed.
        /// </summary>
        public static FrameContext Rent(object payload = null, int maxNodeUpdates = DefaultMaxNodeUpdates)
        {
            if (maxNodeUpdates < 1) throw new ArgumentOutOfRangeException(nameof(maxNodeUpdates));

            var frame = Frames.Rent();
            frame._call.IsRented = true;
            frame._call.MaxNodeUpdates = maxNodeUpdates;
            frame.Payload = payload;
            return frame;
        }

        // Path
        /// <summary>
        /// Adds a child to the end of the path. The next update enters the children of the path one below the other,
        /// whatever their transitioners would choose, and injects their works instead of starting them.
        /// </summary>
        /// <param name="id">The child of the node that the path has reached so far.</param>
        /// <param name="payload">The input of the child, or null for the output of its parent.</param>
        /// <param name="condition">
        /// If the condition of the child has to accept the input and does not, the rest of the path is dropped.
        /// </param>
        /// <returns>This context, so the next call adds a child of this one.</returns>
        public FrameContext SetNext(
            string id,
            object payload = null,
            ConditionOption condition = ConditionOption.Skip)
        {
            id = StateMachineNames.GetName(id);
            if (payload is ConditionOption)
                throw new ArgumentException("Pass the option as the condition, not as a payload.", nameof(payload));
            if (condition < ConditionOption.Default || condition > ConditionOption.Skip)
                throw new ArgumentOutOfRangeException(nameof(condition));

            RequireRented();
            if (!_isRoot) throw new InvalidOperationException("The path of a child is set at its root.");
            if (_call.RunningNodes > 0) throw new InvalidOperationException("A running node uses this context.");

            _path.Add(new PathStep(id, payload, condition));
            return this;
        }

        internal bool TryTakeStep(out PathStep step)
        {
            step = default;
            if (_path.Count == 0) return false;

            step = _path[0];
            _path.RemoveAt(0);
            _taken = step;
            return true;
        }

        // Gives the child that has been taken from the path its payload and the rest of the path.
        internal void PassPath(FrameContext next)
        {
            if (_taken is not { } step || step.Id != next.Id) return;

            if (step.Payload != null) next.Payload = step.Payload;
            next._isInjected = true;
            next._path.AddRange(_path);
            DropPath();
        }

        internal void DropPath()
        {
            _path.Clear();
            _taken = null;
        }

        internal bool TakeInjection()
        {
            var isInjected = _isInjected;
            _isInjected = false;
            return isInjected;
        }

        // Records
        /// <summary>
        /// Gets the context to update or stop a child with. It tells the child which of its parents calls, and a child
        /// that is visited again right away goes on with the same one.
        /// </summary>
        public FrameContext GetOrAddNext(string id, object payload)
        {
            id = StateMachineNames.GetName(id);

            var next = _nexts.Count > 0 ? _nexts[_nexts.Count - 1] : null;
            if (next?.Id != id)
            {
                next = _call.Spares?.Count > 0 ? _call.Spares.Pop() : new FrameContext(_call, false);
                next.Id = id;
                _nexts.Add(next);
            }

            // Another node with a child of the same name may have used this context before.
            next._isInjected = false;
            next.DropPath();
            next.Caller = Node;
            next.Payload = payload;
            return next;
        }

        public void Report(
            ElementType element,
            FrameType frame,
            ExecutionPhase phase,
            OperationInfo result = default) => _reports.Add(new ExecutionReport(element, frame, phase, result));

        internal void SetNode(Node node)
        {
            Node = node;
            Id = node.Id;
        }

        // A node holds its context from Enter to Exit, and the context cannot be reset in between.
        internal void Enter() => _call.RunningNodes++;
        internal void Exit() => _call.RunningNodes--;

        internal void ConsumeUpdate()
        {
            if (_call.UpdateCount >= _call.MaxNodeUpdates)
                throw new InvalidOperationException("The frame exceeded its node update limit.");

            _call.UpdateCount++;
        }

        /// <summary>
        /// Clears the payload, the records, the path, and the update count for the next call, and keeps the
        /// update limit. The contexts of the children are cleared too and serve the next call.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// This is the context of a child, or a node is still running with it.
        /// </exception>
        public void Reset()
        {
            if (!_isRoot) throw new InvalidOperationException("The context of a child is reset with its root.");
            if (_call.RunningNodes > 0) throw new InvalidOperationException("A running node uses this context.");

            _call.UpdateCount = 0;
            Clear(this);

            void Clear(FrameContext context)
            {
                // Spares are taken from the end, so adding them backwards gives each visit its former context.
                for (var i = context._nexts.Count - 1; i >= 0; i--)
                {
                    var next = context._nexts[i];
                    Clear(next);
                    (_call.Spares ??= new Stack<FrameContext>()).Push(next);
                }

                context.Id = null;
                context.Node = null;
                context.Caller = null;
                context.Payload = null;
                context._reports.Clear();
                context._nexts.Clear();
                context._isInjected = false;
                context.DropPath();
            }
        }

        internal static FrameContext Require(IFrameContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var frame = context as FrameContext
                ?? throw new ArgumentException("A FrameContext is required for execution.", nameof(context));

            frame.RequireRented();
            return frame;
        }

        private void RequireRented()
        {
            if (!_call.IsRented) throw new ObjectDisposedException(nameof(FrameContext));
        }

        /// <summary>
        /// Clears the context and gives it back for the next call. Disposing it again changes nothing.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// This is the context of a child, or a node is still running with it.
        /// </exception>
        public void Dispose()
        {
            if (!_isRoot) throw new InvalidOperationException("The context of a child is given back with its root.");
            if (!_call.IsRented) return;
            if (_call.RunningNodes > 0) throw new InvalidOperationException("A running node uses this context.");

            // A full pool disposes what comes back, which must not give the context back once more.
            _call.IsRented = false;
            Frames.Return(this);
        }
    }
}
