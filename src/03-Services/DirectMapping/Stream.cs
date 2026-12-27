using System;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Connects one object that provides something with all who receive it. A request goes to the provider with the
    /// number and the level of a place and is answered at once; a change goes the other way and only says that it is
    /// time to ask again.
    /// </summary>
    public abstract class Stream<T>
    {
        // Front
        public IProvider Provider { get; }
        public bool IsDisposed => Node.IsDisposed;

        // Internal
        internal StreamNode Node { get; }
        private readonly Func<StreamRequest, T> _get;


        // Content
        private protected Stream(IProvider provider, Func<StreamRequest, T> get) =>
            (Provider, Node, _get) = (provider, new StreamNode(provider), get);

        /// <summary>
        /// Nothing is kept from earlier requests, so the answer is always the one of this moment.
        /// </summary>
        /// <param name="number">Tells the place apart from others.</param>
        /// <param name="level">From how far it is seen. 0 is the nearest level.</param>
        public T Get(int number, int level = 0)
        {
            if (level < 0) throw new ArgumentOutOfRangeException(nameof(level), level, null);
            return Get(new StreamRequest(number, level));
        }

        internal T Get(StreamRequest request)
        {
            Node.ThrowIfDisposed();
            return _get(request);
        }

        /// <summary>
        /// Hears once of each change, after everything that depends on it has taken it over. The builder also offers
        /// the end of the provider.
        /// </summary>
        public IEventHubBuilder<StreamEvents> Subscribe(object subscriber) => Node.Subscribe(subscriber);
        public void Unsubscribe(object subscriber) => Node.Unsubscribe(subscriber);
    }
}
