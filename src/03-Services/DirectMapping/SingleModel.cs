using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides one model with one texture. Parts with textures of their own, such as the frame and the glass of a
    /// window, are SingleModels of their own in a SubjectModel.
    /// </summary>
    public class SingleModel : Provider, IModel
    {
        // Front
        public ModelStream ModelStream { get; }

        // Control
        public SourceModel Source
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

        /// <summary>
        /// Where the texture comes from. The one of the Source is used while this is null or has nothing for a place.
        /// </summary>
        public TextureStream TextureStream
        {
            get => _texture.Stream;
            set => _texture.Connect(value);
        }

        // Internal
        private protected override StreamNode Node => ModelStream.Node;
        private readonly StreamInput<TextureStream, SourceTexture> _texture;
        private SourceModel _source;


        // Content
        public SingleModel(
            DirectMappingSpace space,
            SourceModel source,
            TextureStream textureStream = null,
            Guid? id = null,
            string name = null,
            string file = null) : base(space, id, name, file)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            ModelStream = new ModelStream(this, request => new[]
            {
                _source.Cover(request.GetCover() ?? TextureStream?.Get(request)),
            });

            _texture = new StreamInput<TextureStream, SourceTexture>(Node);
            TextureStream = textureStream;
            Join();
        }

        public IReadOnlyList<SourceModel> Get(int number, int level = 0) => ModelStream.Get(number, level);

        public override void Dispose()
        {
            _texture.Disconnect();
            base.Dispose();
        }
    }
}
