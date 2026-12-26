using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The place of a Stream among the others, without what it carries. The objects of this module are its receivers
    /// and take over a change first; subscribers from outside hear of it after that. So a subscriber may ask at once,
    /// and one that fails never cuts the connections between the objects.
    /// </summary>
    internal class StreamNode
    {
        // Front
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly object _provider;
        private readonly List<(StreamNode Node, Action OnEnded)> _receivers = new();
        // Created on first use, because most Streams are only used inside this module.
        private EventHub<StreamEvents> _eventHub;
        private bool _hasNews;
        private bool _isPublishing;


        // Content --------------------
        // Construction
        public StreamNode(object provider) => _provider = provider;

        // Receivers
        /// <summary>
        /// Connects an object of this module by the node of its own Stream. It has to let go in onEnded, which comes
        /// when this node is disposed.
        /// </summary>
        public void Attach(StreamNode receiver, Action onEnded)
        {
            ThrowIfDisposed();
            receiver.ThrowIfDisposed();
            if (receiver.GetAffected().Contains(this))
                throw new InvalidOperationException("The connection would come back to where it starts.");

            _receivers.Add((receiver, onEnded));
        }

        public void Detach(StreamNode receiver) => _receivers.RemoveAll(each => each.Node == receiver);

        // This node and all that depend on it, each of them once.
        private HashSet<StreamNode> GetAffected()
        {
            var affected = new HashSet<StreamNode>();
            Visit(this);
            return affected;

            void Visit(StreamNode node)
            {
                if (!affected.Add(node)) return;
                foreach (var (next, _) in node._receivers) Visit(next);
            }
        }

        // Subscribers
        public IEventHubBuilder<StreamEvents> Subscribe(object subscriber)
        {
            ThrowIfDisposed();
            _eventHub ??= new EventHub<StreamEvents>(_provider);
            return _eventHub.Connect(subscriber);
        }

        public void Unsubscribe(object subscriber) => _eventHub?.Disconnect(subscriber);

        // Changes
        public void Notify() => RunAll(GetAffected().Select(node => (Action)node.Publish));

        // The hub skips an update that a subscriber causes while it is being told, so that one is made up for here.
        private void Publish()
        {
            if (_eventHub == null) return;
            _hasNews = true;
            if (_isPublishing) return;
            _isPublishing = true;

            try
            {
                while (_hasNews && !IsDisposed)
                {
                    _hasNews = false;
                    _eventHub.Update(StreamEvents.Changed);
                }
            }
            finally
            {
                (_hasNews, _isPublishing) = (false, false);
            }
        }

        // The first failure is thrown after everyone had a turn.
        private static void RunAll(IEnumerable<Action> actions)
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

        // Disposal
        public void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(_provider.GetType().Name);
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            var affected = GetAffected();
            affected.Remove(this);
            var receivers = _receivers.ToArray();
            _receivers.Clear();
            foreach (var (_, onEnded) in receivers) onEnded();

            RunAll(affected.Select(node => (Action)node.Publish).Prepend(() => _eventHub?.Dispose()));
        }
    }
}
