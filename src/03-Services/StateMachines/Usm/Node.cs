using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.StateMachines.Usm.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm
{
    /// <summary>
    /// A step of a state machine. Several parents in a tree can have the same node as their child, but only one of
    /// them runs it at a time and gets its result.
    /// </summary>
    public class Node : INode
    {
        // Front
        public string Id { get; }
        public IReadOnlyList<INode> Children { get; }
        public IWork Work { get; }
        public ITransitioner Transitioner { get; }
        public AbortPolicies AbortPolicies { get; }
        public bool IsActive { get; private set; }
        public OperationInfo LastResult { get; private set; }

        // Control
        public ReframeOption ReframeOption
        {
            get => _reframe;
            set
            {
                if (value < ReframeOption.None || value > ReframeOption.CheckConditionThenUpdate)
                    throw new ArgumentOutOfRangeException(nameof(value));

                _reframe = value;
                _reframeVersion++;
            }
        }

        // Internal
        private static readonly ConditionalWeakTable<object, Node> _owners = new();
        private readonly Node[] _children;
        private readonly List<Node> _parents = new();
        // The parent that runs the node, or has run it last.
        private Node _parent;
        private Node _root;
        private int _initialization;
        private int _updating;
        private bool _stopping;
        private bool _cancelled;
        private bool _workActive;
        private bool _transitionerActive;
        private ReframeOption _reframe;
        private long _reframeVersion;

        private class IdentityComparer : IEqualityComparer<object>
        {
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }


        // Content --------------------
        // Construction
        public Node(
            string id,
            IWork work = null,
            ITransitioner transitioner = null,
            IEnumerable<Node> children = null,
            AbortPolicies abortPolicies = AbortPolicies.None)
        {
            Id = StateMachineNames.GetName(id);
            if ((abortPolicies & ~(AbortPolicies.Self | AbortPolicies.LowerPriority | AbortPolicies.StopOnFailure)) != 0)
                throw new ArgumentOutOfRangeException(nameof(abortPolicies));

            Work = work ?? new Work();
            Transitioner = transitioner;
            AbortPolicies = abortPolicies;
            _children = children?.ToArray() ?? Array.Empty<Node>();
            if (_children.Any(child => child == null)) throw new ArgumentException("A child cannot be null.", nameof(children));
            Children = Array.AsReadOnly(_children);
        }

        public void Initialize(object owner = null, PropertyBag blackboard = null)
        {
            if (_root != null || Interlocked.CompareExchange(ref _initialization, 1, 0) != 0)
                throw new InvalidOperationException("Initialize the root exactly once.");

            // Every node is here once, after its children.
            var nodes = new List<Node>();
            var visited = new HashSet<object>(new IdentityComparer());
            var resources = new HashSet<object>(new IdentityComparer());

            try
            {
                Validate(this);
                foreach (var node in nodes)
                {
                    _owners.Add(node.Work, node);
                    if (node.Transitioner != null) _owners.Add(node.Transitioner, node);
                    node._root = this;
                    foreach (var child in node._children) child._parents.Add(node);
                }

                blackboard ??= new PropertyBag();
                foreach (var node in nodes)
                {
                    node.Work.Initialize(owner, blackboard);
                    node.Transitioner?.Initialize(owner, blackboard, node.Children);
                }

                _initialization = 2;
            }
            catch
            {
                _initialization = 3;
                throw;
            }

            void Validate(Node node)
            {
                // Another parent has led here before. A node never leads back to itself, as children are made first.
                if (!visited.Add(node)) return;
                if (node._root != null || (!ReferenceEquals(node, this) && node._initialization != 0))
                    throw new InvalidOperationException("A node already belongs to an initialized or failed tree.");
                if (node._children.Length > 0 && node.Transitioner == null)
                    throw new InvalidOperationException("A node with children requires a transitioner.");

                Claim(node.Work);
                if (node.Transitioner != null) Claim(node.Transitioner);
                var ids = new HashSet<string>(StringComparer.Ordinal);

                foreach (var child in node._children)
                {
                    if (!ids.Add(child.Id)) throw new InvalidOperationException("Sibling IDs must be unique.");
                    Validate(child);
                }

                if (node.Transitioner is Parallel) ValidateBranches(node);
                nodes.Add(node);
            }

            void Claim(object resource)
            {
                if (!resources.Add(resource) || _owners.TryGetValue(resource, out _))
                    throw new InvalidOperationException("Work and transitioner instances cannot be shared.");
            }

            // The branches run at the same time, and a node can only run for one parent.
            void ValidateBranches(Node parallel)
            {
                var branches = new Dictionary<object, Node>(new IdentityComparer());
                foreach (var branch in parallel._children) Assign(branch, branch);

                void Assign(Node node, Node branch)
                {
                    if (branches.TryGetValue(node, out var other))
                    {
                        if (other == branch) return;
                        throw new InvalidOperationException("The branches of a Parallel cannot share a node.");
                    }

                    branches.Add(node, branch);
                    foreach (var child in node._children) Assign(child, branch);
                }
            }
        }

        // Execution
        public bool CheckCondition(object input)
        {
            RequireInitialized();
            return Work.CheckCondition(input);
        }

        /// <summary>
        /// Updates the node with a context that is rented for this call only, so its records are not kept.
        /// To read them, pass a context of your own instead.
        /// </summary>
        public OperationInfo Update(object payload = null)
        {
            if (payload is IFrameContext)
                throw new ArgumentException("Pass a context as an IFrameContext, not as a payload.", nameof(payload));

            using var frame = FrameContext.Rent(payload);
            return Update(frame);
        }

        /// <summary>
        /// Updates the node with a context of the caller, which keeps the records of the call.
        /// If the context has a path, the update enters the children of the path and uses it up.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// The path leads to an unknown child or past a transitioner that cannot follow it. Nothing has run then.
        /// </exception>
        public OperationInfo Update(IFrameContext context)
        {
            RequireInitialized();
            var frame = FrameContext.Require(context);
            var parent = RequireParent(frame);
            for (var ancestor = parent; ancestor != null; ancestor = ancestor._parent)
            {
                if (!ancestor.IsActive)
                    throw new InvalidOperationException("A child cannot run while an ancestor is inactive.");
            }

            RequirePath(frame);
            if (_stopping || _root._stopping || Interlocked.CompareExchange(ref _updating, 1, 0) != 0)
                throw new InvalidOperationException("Node updates cannot overlap or run during stopping.");

            _parent = parent;
            _cancelled = false;
            frame.Enter();
            try
            {
                RunOnce(frame);
                while (!_cancelled && _reframe != ReframeOption.None)
                {
                    var request = _reframe;
                    var version = _reframeVersion;

                    if (request == ReframeOption.CheckConditionThenUpdate)
                    {
                        var accepted = CheckCondition(frame.Payload);
                        if (_cancelled) break;
                        if (!accepted)
                        {
                            RejectCondition(frame);
                            _reframe = ReframeOption.None;
                            break;
                        }
                    }

                    RunOnce(frame);
                    // A callback may replace even an identical request while this one is being consumed.
                    if (_reframeVersion == version) _reframe = ReframeOption.None;
                }

                return LastResult;
            }
            catch (Exception error)
            {
                _reframe = ReframeOption.None;
                LastResult = new OperationInfo(DetailedOperationStatus.Failure, frame.Payload);
                frame.Report(ElementType.Node, FrameType.Update, ExecutionPhase.Exited, LastResult);
                try { StopCore(frame, DetailedOperationStatus.Failure); }
                catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                throw;
            }
            finally
            {
                // What the update has not reached would lead the next one astray.
                frame.DropPath();
                frame.Exit();
                if (_cancelled) _reframe = ReframeOption.None;
                Volatile.Write(ref _updating, 0);
            }
        }

        private void RunOnce(FrameContext frame)
        {
            frame.SetNode(this);
            frame.ConsumeUpdate();
            frame.Report(ElementType.Node, FrameType.Update, ExecutionPhase.Entered);
            IsActive = true;
            LastResult = new OperationInfo(DetailedOperationStatus.Running, frame.Payload);

            if (frame.TakeInjection())
            {
                var wasActive = _workActive;
                _workActive = true;
                frame.Report(ElementType.Work, FrameType.Inject, ExecutionPhase.Entered);
                Work.Inject(frame.Payload, wasActive);
                frame.Report(ElementType.Work, FrameType.Inject, ExecutionPhase.Exited);
                if (!IsActive) return;
            }
            else if (!_workActive)
            {
                _workActive = true;
                frame.Report(ElementType.Work, FrameType.Start, ExecutionPhase.Entered);
                Work.Start(frame.Payload);
                frame.Report(ElementType.Work, FrameType.Start, ExecutionPhase.Exited);
                if (!IsActive) return;
            }

            frame.Report(ElementType.Work, FrameType.Update, ExecutionPhase.Entered);
            var result = Work.Update(frame.Payload);
            frame.Report(ElementType.Work, FrameType.Update, ExecutionPhase.Exited, result);
            if (!IsActive) return;
            Accept(result);

            if (result.IsRunning && Transitioner != null)
            {
                if (!_transitionerActive)
                {
                    _transitionerActive = true;
                    frame.Report(ElementType.Transitioner, FrameType.Start, ExecutionPhase.Entered);
                    Transitioner.Start(frame.Payload, frame);
                    frame.Report(ElementType.Transitioner, FrameType.Start, ExecutionPhase.Exited);
                    if (!IsActive) return;
                }

                frame.Report(ElementType.Transitioner, FrameType.Update, ExecutionPhase.Entered);
                result = Transitioner.Update(frame);
                frame.Report(ElementType.Transitioner, FrameType.Update, ExecutionPhase.Exited, result);
                if (!IsActive) return;
                Accept(result);
            }

            frame.Report(ElementType.Node, FrameType.Update, ExecutionPhase.Exited, LastResult);
            if (LastResult.IsStopped) StopCore(frame, LastResult.DetailedOperationStatus);

            void Accept(OperationInfo info)
            {
                if (info.OperationStatus == OperationStatus.NeverRun)
                    throw new InvalidOperationException("Update must return a running or terminal operation.");

                LastResult = info;
                frame.Payload = info.Result;
            }
        }

        internal OperationInfo RejectCondition(FrameContext frame)
        {
            RequireParent(frame);
            frame.SetNode(this);
            frame.ConsumeUpdate();
            LastResult = new OperationInfo(DetailedOperationStatus.HaltedBySelf, frame.Payload);
            _reframe = ReframeOption.None;
            StopCore(frame, DetailedOperationStatus.HaltedBySelf);
            frame.Report(ElementType.Node, FrameType.Update, ExecutionPhase.Exited, LastResult);
            return LastResult;
        }

        /// <summary>
        /// Stops the node with a context that is rented for this call only, so its records are not kept.
        /// </summary>
        public void Stop(DetailedOperationStatus reason = DetailedOperationStatus.HaltedByExternal)
        {
            using var frame = FrameContext.Rent();
            Stop(frame, reason);
        }

        /// <summary>
        /// Stops the node with a context of the caller, which keeps the records of the call.
        /// </summary>
        public void Stop(
            IFrameContext context,
            DetailedOperationStatus reason = DetailedOperationStatus.HaltedByExternal)
        {
            RequireInitialized();
            var frame = FrameContext.Require(context);
            if (!new OperationInfo(reason).IsStopped)
                throw new ArgumentException("A stop reason must be terminal.", nameof(reason));

            if (!IsActive && _updating == 0) return;
            // The run belongs to another parent when this one has already left the node.
            if (FindCaller(frame) is { } caller && caller != _parent) return;
            _cancelled = true;
            _reframe = ReframeOption.None;
            frame.Enter();

            try { StopCore(frame, reason); }
            finally
            {
                frame.Exit();
                if (_cancelled) _reframe = ReframeOption.None;
            }
        }

        private void StopCore(FrameContext frame, DetailedOperationStatus reason)
        {
            if (!IsActive) return;
            IsActive = false;
            LastResult = new OperationInfo(reason, LastResult.Result);
            _stopping = true;
            frame.SetNode(this);
            frame.Report(ElementType.Node, FrameType.Stop, ExecutionPhase.Entered);
            List<Exception> errors = null;

            try
            {
                foreach (var child in _children)
                {
                    if (!child.IsActive || child._parent != this) continue;
                    try
                    {
                        child.Stop(
                            frame.GetOrAddNext(child.Id, child.LastResult.Result),
                            DetailedOperationStatus.HaltedByParent);
                    }
                    catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
                }

                if (_transitionerActive)
                {
                    _transitionerActive = false;
                    frame.Report(ElementType.Transitioner, FrameType.Stop, ExecutionPhase.Entered);
                    try { Transitioner.Stop(reason, frame); }
                    catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
                    frame.Report(ElementType.Transitioner, FrameType.Stop, ExecutionPhase.Exited, LastResult);
                }

                if (_workActive)
                {
                    _workActive = false;
                    frame.Report(ElementType.Work, FrameType.Stop, ExecutionPhase.Entered);
                    try { Work.Stop(reason); }
                    catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
                    frame.Report(ElementType.Work, FrameType.Stop, ExecutionPhase.Exited, LastResult);
                }
            }
            finally
            {
                _stopping = false;
                frame.Report(ElementType.Node, FrameType.Stop, ExecutionPhase.Exited, LastResult);
            }

            if (errors?.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
            if (errors != null) throw new AggregateException(errors);
        }

        // Requirements
        private void RequireInitialized()
        {
            if (_root?._initialization != 2)
                throw new InvalidOperationException("The tree has not been initialized successfully.");
        }

        private void RequirePath(FrameContext frame)
        {
            var node = this;
            for (var i = 0; i < frame.Path.Count; i++)
            {
                var id = frame.Path[i].Id;
                Node next = null;
                foreach (var child in node._children)
                {
                    if (child.Id == id) next = child;
                }

                if (next == null) throw new InvalidOperationException($"Unknown child on the path: {id}.");
                if (node.Transitioner is not Transitioner { FollowsPath: true })
                    throw new InvalidOperationException($"The transitioner of {node.Id} cannot follow a path.");

                node = next;
            }
        }

        // Finds the parent that a run with this context belongs to. Null for the root.
        private Node RequireParent(FrameContext frame)
        {
            if (_parents.Count == 0) return null;
            if (_parents.Count == 1) return _parents[0];

            var caller = FindCaller(frame);
            if (!IsActive && _updating == 0)
            {
                return caller ?? throw new InvalidOperationException(
                    "A node with several parents is started by one of them, with a context from its GetOrAddNext.");
            }

            if (caller != null && caller != _parent)
                throw new InvalidOperationException("Another parent runs this node.");

            return _parent;
        }

        // The host calls with a context of its own, which comes from no parent.
        private Node FindCaller(FrameContext frame)
        {
            foreach (var parent in _parents)
            {
                if (parent == frame.Caller) return parent;
            }

            return null;
        }
    }
}

