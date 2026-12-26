namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The one Stream that an object receives through one of its properties, or none.
    /// </summary>
    internal class StreamInput<TStream, T> where TStream : Stream<T>
    {
        // Front
        public TStream Stream { get; private set; }

        // Internal
        private readonly StreamNode _receiver;


        // Content
        public StreamInput(StreamNode receiver) => _receiver = receiver;

        public void Connect(TStream stream)
        {
            _receiver.ThrowIfDisposed();
            if (stream == Stream) return;

            // Refuses a wrong one before the present one is let go.
            stream?.Node.Attach(_receiver, () => Stream = null);
            Disconnect();
            Stream = stream;
            _receiver.Notify();
        }

        // Leaves without telling anyone, for an object that ends.
        public void Disconnect()
        {
            Stream?.Node.Detach(_receiver);
            Stream = null;
        }
    }
}
