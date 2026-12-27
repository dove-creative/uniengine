using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides the same texture for every place.
    /// </summary>
    public class SingleTexture : Provider, ITexture
    {
        // Front
        public TextureStream TextureStream { get; }

        // Control
        public SourceTexture Source
        {
            get => _source;
            set
            {
                Node.ThrowIfDisposed();
                if (value == null) throw new ArgumentNullException(nameof(value));
                if (value == _source) return;

                _source = value;
                Node.Notify();
            }
        }

        // Internal
        private protected override StreamNode Node => TextureStream.Node;
        private SourceTexture _source;


        // Content
        public SingleTexture(
            DirectMappingSpace space,
            SourceTexture source,
            Guid? id = null,
            string name = null,
            string file = null) : base(space, id, name, file)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            TextureStream = new TextureStream(this, _ => _source);
            Join();
        }

        public SourceTexture Get(int number, int level = 0) => TextureStream.Get(number, level);
    }
}
