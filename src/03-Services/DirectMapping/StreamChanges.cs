using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Tells the subscribers in a space about changes, and keeps what belongs together until all of it is done.
    /// </summary>
    internal class StreamChanges
    {
        // Internal
        private readonly HashSet<StreamNode> _waiting = new();
        private int _depth;


        // Content
        /// <summary>
        /// Subscribers hear once of everything that the action changes, and never see the steps between.
        /// </summary>
        public void Together(Action change)
        {
            _depth++;
            try
            {
                change();
            }
            finally
            {
                _depth--;
                if (_depth == 0)
                {
                    var nodes = _waiting.ToArray();
                    _waiting.Clear();
                    Tell(nodes);
                }
            }
        }

        public void Tell(IEnumerable<StreamNode> nodes)
        {
            if (_depth > 0) _waiting.UnionWith(nodes);
            else RunAll(nodes.Select(node => (Action)node.Publish));
        }

        /// <summary>
        /// Throws the first failure after everyone had a turn.
        /// </summary>
        public static void RunAll(IEnumerable<Action> actions)
        {
            ExceptionDispatchInfo failure = null;
            foreach (var action in actions.ToArray())
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure ??= ExceptionDispatchInfo.Capture(exception);
                }
            }

            failure?.Throw();
        }
    }
}
