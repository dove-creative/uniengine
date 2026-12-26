using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides one model with one texture. Parts with textures of their own, such as the frame and the glass of a
    /// window, are Models of their own in a SubjectModel.
    /// </summary>
    public class Model : IModel, IDisposable
    {
        // Front
        public ModelStream ModelStream { get; }

        // Property
        public bool IsDisposed => ModelStream.IsDisposed;

        // Control
        public SourceModel Source
        {
            get => _source;
            set
            {
                ModelStream.Node.ThrowIfDisposed();
                if (value == null) throw new ArgumentNullException(nameof(value));
                if (value == _source) return;

                _source = value;
                ModelStream.Node.Notify();
            }
        }

        /// <summary>
        /// Where the texture comes from. The one of the Source is used while this is null or has nothing for a place.
        /// </summary>
        public TextureStream TextureStream
        {
            get => _texture.Stream;
            set => _texture.Connect(value);
        }

        // Internal
        private readonly StreamInput<TextureStream, SourceTexture> _texture;
        private SourceModel _source;


        // Content
        public Model(SourceModel source, TextureStream textureStream = null)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            ModelStream = new ModelStream(this, number => new[] { _source.Cover(TextureStream?.Get(number)) });
            _texture = new StreamInput<TextureStream, SourceTexture>(ModelStream.Node);
            TextureStream = textureStream;
        }

        public IReadOnlyList<SourceModel> Get(int number) => ModelStream.Get(number);

        public void Dispose()
        {
            _texture.Disconnect();
            ModelStream.Node.Dispose();
        }
    }
}
