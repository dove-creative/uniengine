using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.StateMachines.Usm.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm
{
    public abstract class Transitioner : ITransitioner
    {
        // Front
        /// <summary>
        /// Whether Update takes the next child from the path of its context with TryTakePath before it chooses one.
        /// An update whose path leads past another transitioner is rejected.
        /// </summary>
        public virtual bool FollowsPath => false;

        // Internal
        protected IReadOnlyList<INode> Children { get; private set; }
        protected bool IsRunning { get; private set; }
        /// <summary>
        /// The selected child of a transitioner that runs one child at a time.
        /// </summary>
        protected INode Current { get; private set; }
        private INode[] _children;


        // Content
        public virtual void Initialize(object owner, PropertyBag blackboard, IEnumerable<INode> children)
        {
            if (Children != null) throw new InvalidOperationException("The transitioner is already initialized.");
            if (children == null) throw new ArgumentNullException(nameof(children));
            _children = children.ToArray();
            Children = Array.AsReadOnly(_children);
        }

        public virtual void Start(object input, IFrameContext context) => IsRunning = true;
        public abstract OperationInfo Update(IFrameContext context);

        public virtual void Stop(DetailedOperationStatus reason, IFrameContext context)
        {
            IsRunning = false;
            Current = null;
        }

        /// <summary>
        /// Tells whether the transitions of this transitioner check the condition of the child that they enter.
        /// </summary>
        protected virtual bool ChecksConditionOf(INode child) => true;

        /// <summary>
        /// Selects the next child on the path of the context, and UpdateChild enters it afterwards.
        /// If the child has to accept its input and does not, the path is dropped, and the transitioner chooses as
        /// usual.
        /// </summary>
        /// <returns>
        /// Whether the child is selected. Other children do not preempt it, and its condition is not checked again,
        /// in this update.
        /// </returns>
        protected bool TryTakePath(FrameContext frame)
        {
            if (!frame.TryTakeStep(out var step)) return false;

            // An update with an unknown child on its path has been rejected before it began.
            INode child = null;
            foreach (var candidate in _children)
            {
                if (candidate.Id == step.Id) child = candidate;
            }

            if (step.Condition == ConditionOption.Check
                || (step.Condition == ConditionOption.Default && ChecksConditionOf(child)))
            {
                var accepted = child.CheckCondition(step.Payload ?? frame.Payload);
                if (!IsRunning) return false;
                if (!accepted)
                {
                    frame.DropPath();
                    return false;
                }
            }

            Select(child, frame);
            return IsRunning;
        }

        /// <summary>
        /// Makes the child the current one and stops the one before. A child that is already the current one goes on.
        /// </summary>
        protected void Select(INode child, FrameContext frame)
        {
            if (Current == child) return;

            var previous = Current;
            Current = null;
            if (previous?.IsActive == true)
            {
                previous.Stop(
                    frame.GetOrAddNext(previous.Id, previous.LastResult.Result),
                    DetailedOperationStatus.Preempted);
            }

            if (IsRunning) Current = child;
        }

        protected void ClearCurrent() => Current = null;

        protected OperationInfo UpdateChild(INode child, FrameContext frame, bool checkCondition)
        {
            var childFrame = frame.GetOrAddNext(child.Id, frame.Payload);
            frame.PassPath(childFrame);
            if (checkCondition)
            {
                var accepted = child.CheckCondition(frame.Payload);
                if (!IsRunning) return Running(frame);
                if (!accepted)
                {
                    var rejected = ((Node)child).RejectCondition(childFrame);
                    return rejected;
                }
            }

            var result = child.Update(childFrame);
            if (IsRunning) frame.Payload = result.Result;
            return result;
        }

        protected OperationInfo Running(IFrameContext context) =>
            new OperationInfo(DetailedOperationStatus.Running, context.Payload);
    }
}

