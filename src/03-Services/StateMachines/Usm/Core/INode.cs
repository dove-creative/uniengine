using System.Collections.Generic;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm.Core
{
    public interface INode
    {
        string Id { get; }
        IReadOnlyList<INode> Children { get; }
        IWork Work { get; }
        ITransitioner Transitioner { get; }
        AbortPolicies AbortPolicies { get; }
        ReframeOption ReframeOption { get; set; }
        bool IsActive { get; }
        OperationInfo LastResult { get; }

        /// <param name="owner">The object that the tree works for.</param>
        /// <param name="blackboard">
        /// The values that all works and transitioners of the tree share, or null for an empty blackboard.
        /// </param>
        void Initialize(object owner = null, PropertyBag blackboard = null);
        bool CheckCondition(object input);
        OperationInfo Update(IFrameContext context);
        void Stop(IFrameContext context, DetailedOperationStatus reason = DetailedOperationStatus.HaltedByExternal);
    }
}

