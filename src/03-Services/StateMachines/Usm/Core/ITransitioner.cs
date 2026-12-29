using System.Collections.Generic;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm.Core
{
    public interface ITransitioner
    {
        void Initialize(object owner, PropertyBag blackboard, IEnumerable<INode> children);
        void Start(object input, IFrameContext context);
        OperationInfo Update(IFrameContext context);
        void Stop(DetailedOperationStatus reason, IFrameContext context);
    }
}

