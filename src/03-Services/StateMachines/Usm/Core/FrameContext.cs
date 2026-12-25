using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm.Core
{
    public class FrameContext : IFrameContext, IReusable
    {
        // Front
        public string Id { get; private set; }
        public object Payload { get; set; }
        public IReadOnlyList<ExecutionReport> Reports { get; }
        public IReadOnlyList<FrameContext> Nexts { get; }
        public int UpdateCount => _call.UpdateCount;
        public int MaxNodeUpdates => _call.MaxNodeUpdates;
        IReadOnlyList<IFrameContext> IFrameContext.Nexts => Nexts;

        // Internal
        // The node that runs with this context.
        internal Node Node { get; private set; }
        // The parent that has given this context to one of its children. Null when the host has made it.
        internal Node Caller { get; private set; }
        private readonly List<ExecutionReport> _reports = new();
        private readonly List<FrameContext> _nexts = new();
        private readonly CallState _call;
        private readonly bool _isRoot;

        // Shared by the root context and the contexts below it. Any node can take any spare context,
        // so a tree of contexts never keeps more of them than its largest call needed.
        private class CallState
        {
            public int UpdateCount;
            public int MaxNodeUpdates;
            public int RunningNodes;
            public Stack<FrameContext> Spares;
        }


        // Content
        public FrameContext(object payload = null, int maxNodeUpdates = 1024) : this(new CallState())
        {
            if (maxNodeUpdates < 1) throw new ArgumentOutOfRangeException(nameof(maxNodeUpdates));

            Payload = payload;
            _isRoot = true;
            _call.MaxNodeUpdates = maxNodeUpdates;
        }

        private FrameContext(CallState call)
        {
            _call = call;
            Reports = _reports.AsReadOnly();
            Nexts = _nexts.AsReadOnly();
        }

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
                next = _call.Spares?.Count > 0 ? _call.Spares.Pop() : new FrameContext(_call);
                next.Id = id;
                _nexts.Add(next);
            }

            // Another node with a child of the same name may have used this context before.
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
        /// Clears the payload, the records, and the update count for the next call, and keeps the update limit.
        /// The contexts of the children are cleared too and serve the next call.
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
            }
        }

        internal static FrameContext Require(IFrameContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            return context as FrameContext
                ?? throw new ArgumentException("A FrameContext is required for execution.", nameof(context));
        }
    }
}
