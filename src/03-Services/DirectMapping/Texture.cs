using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides the same texture for every place.
    /// </summary>
    public class Texture : ITexture, IDisposable
    {
        // Front
        public TextureStream TextureStream { get; }

        // Property
        public bool IsDisposed => TextureStream.IsDisposed;

        // Control
        public SourceTexture Source
        {
            get => _source;
            set
            {
                TextureStream.Node.ThrowIfDisposed();
                if (value == null) throw new ArgumentNullException(nameof(value));
                if (value == _source) return;

                _source = value;
                TextureStream.Node.Notify();
            }
        }

        // Internal
        private SourceTexture _source;


        // Content
        public Texture(SourceTexture source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            TextureStream = new TextureStream(this, _ => _source);
        }

        public SourceTexture Get(int number) => TextureStream.Get(number);

        public void Dispose() => TextureStream.Node.Dispose();
    }
}
