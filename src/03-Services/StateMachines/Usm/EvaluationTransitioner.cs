using System;
using BlackThunder.UniEngine.StateMachines.Usm.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm
{
    public abstract class EvaluationTransitioner : Transitioner
    {
        public LoopType LoopType { get; }
        protected int CurrentIndex
        {
            get
            {
                for (var i = 0; i < Children.Count; i++)
                {
                    if (Children[i] == Current) return i;
                }

                return -1;
            }
        }


        protected EvaluationTransitioner(LoopType loopType = LoopType.None)
        {
            if (loopType < LoopType.None || loopType > LoopType.Forced)
                throw new ArgumentOutOfRangeException(nameof(loopType));

            LoopType = loopType;
        }

        protected void TryPreempt(FrameContext frame)
        {
            var current = CurrentIndex;
            for (var i = 0; i < current && IsRunning; i++)
            {
                var child = Children[i];
                if ((child.AbortPolicies & AbortPolicies.LowerPriority) == 0) continue;
                var accepted = child.CheckCondition(frame.Payload);
                if (!IsRunning) return;
                if (!accepted) continue;
                Select(child, frame);
                return;
            }
        }

        protected OperationInfo UpdateCurrent(FrameContext frame, bool checkCondition)
        {
            var result = UpdateChild(
                Current, frame, checkCondition && (Current.AbortPolicies & AbortPolicies.Self) != 0);

            if (result.IsStopped) ClearCurrent();
            return result;
        }

        protected OperationInfo FinishRound(bool success, object result)
        {
            ClearCurrent();
            var repeat = LoopType == LoopType.Forced || (LoopType == LoopType.Conditional && success);
            return new OperationInfo(
                repeat ? DetailedOperationStatus.Running
                    : success ? DetailedOperationStatus.ChildCompleted : DetailedOperationStatus.ChildFailed,
                result);
        }
    }
}

