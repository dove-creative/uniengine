using System;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Connects one object that provides something with all who receive it. A request goes to the provider with the
    /// number of a place and is answered at once; a change goes the other way and only says that it is time to ask
    /// again.
    /// </summary>
    public abstract class Stream<T>
    {
        // Front
        public IProvider Provider { get; }
        public bool IsDisposed => Node.IsDisposed;

        // Internal
        internal StreamNode Node { get; }
        private readonly Func<int, T> _get;


        // Content
        private protected Stream(IProvider provider, Func<int, T> get) =>
            (Provider, Node, _get) = (provider, new StreamNode(provider), get);

        /// <summary>
        /// Nothing is kept from earlier requests, so the answer is always the one of this moment.
        /// </summary>
        public T Get(int number)
        {
            Node.ThrowIfDisposed();
            return _get(number);
        }

        /// <summary>
        /// Hears once of each change, after everything that depends on it has taken it over. The builder also offers
        /// the end of the provider.
        /// </summary>
        public IEventHubBuilder<StreamEvents> Subscribe(object subscriber) => Node.Subscribe(subscriber);
        public void Unsubscribe(object subscriber) => Node.Unsubscribe(subscriber);
    }
}
