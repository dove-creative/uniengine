using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.StateMachines.Usm.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm
{
    public abstract class ExplicitTransitioner : Transitioner
    {
        private Dictionary<string, INode> _children;


        public override void Initialize(object owner, PropertyBag blackboard, IEnumerable<INode> children)
        {
            base.Initialize(owner, blackboard, children);
            _children = Children.ToDictionary(child => child.Id, StringComparer.Ordinal);
        }

        protected void ValidateId(string id)
        {
            if (id != null && _children != null && !_children.ContainsKey(id))
                throw new InvalidOperationException($"Unknown child: {id}.");
        }

        protected override bool ChecksConditionOf(INode child) => (child.AbortPolicies & AbortPolicies.Self) != 0;

        protected void Select(string id, FrameContext frame) => Select(id == null ? null : _children[id], frame);

        protected OperationInfo UpdateCurrent(FrameContext frame, bool checkCondition = true) =>
            UpdateChild(Current, frame, checkCondition && ChecksConditionOf(Current));
    }
}

