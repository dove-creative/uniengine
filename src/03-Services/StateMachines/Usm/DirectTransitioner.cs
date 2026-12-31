using System.Collections.Generic;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.StateMachines.Usm.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm
{
    public class DirectTransitioner : ExplicitTransitioner
    {
        public override bool FollowsPath => true;
        private bool _hasNext;
        private string _next;


        public void SetNext(string id)
        {
            if (id != null) id = StateMachineNames.GetName(id);
            ValidateId(id);
            _next = id;
            _hasNext = true;
        }

        public override void Initialize(object owner, PropertyBag blackboard, IEnumerable<INode> children)
        {
            base.Initialize(owner, blackboard, children);
            if (_hasNext) ValidateId(_next);
        }

        public override OperationInfo Update(IFrameContext context)
        {
            var frame = FrameContext.Require(context);
            if (!IsRunning) return Running(frame);

            var hadNext = _hasNext;
            _hasNext = false;
            var onPath = TryTakePath(frame);
            if (!IsRunning) return Running(frame);

            // A path replaces the requests made before it, but not those that its transition has caused.
            if (!onPath) _hasNext |= hadNext;
            if (!onPath && _hasNext)
            {
                var next = _next;
                _hasNext = false;
                Select(next, frame);
                if (!IsRunning) return Running(frame);
                if (next == null) return new OperationInfo(DetailedOperationStatus.ChildCompleted, frame.Payload);
            }

            if (Current == null) return Running(frame);
            var result = UpdateCurrent(frame, !onPath);
            // Requests made by a child apply at the next transitioner update.
            return !IsRunning || _hasNext ? Running(frame) : result;
        }

        public override void Stop(DetailedOperationStatus reason, IFrameContext context)
        {
            base.Stop(reason, context);
            _hasNext = false;
            _next = null;
        }
    }
}

