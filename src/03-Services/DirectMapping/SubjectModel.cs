using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Several models as one. Without weights they all stand together at each place, such as the frame and the glass of
    /// a window. With weights one of them is picked for each place, such as one of several windows.
    /// </summary>
    public class SubjectModel : SubjectProvider<IReadOnlyList<SourceModel>>, IModel
    {
        // Front
        public ModelStream ModelStream { get; }

        // Control
        /// <summary>
        /// Covers all models of the group with this texture, whatever they have themselves. Null for none, and a group
        /// around this one goes before it.
        /// </summary>
        public TextureStream TextureOverride
        {
            get => _override.Stream;
            set => _override.Connect(value);
        }

        // Internal
        private protected override StreamNode Node => ModelStream.Node;
        private readonly StreamInput<TextureStream, SourceTexture> _override;


        // Content
        public SubjectModel(
            DirectMappingSpace space,
            int? seed = null,
            Guid? id = null,
            string name = null,
            string file = null) : base(space, seed, id, name, file)
        {
            ModelStream = new ModelStream(this, Collect);
            _override = new StreamInput<TextureStream, SourceTexture>(ModelStream.Node);
            Join();
        }

        public IReadOnlyList<SourceModel> Get(int number, int level = 0) => ModelStream.Get(number, level);

        private IReadOnlyList<SourceModel> Collect(StreamRequest request)
        {
            var covered = request.CoverWith(TextureOverride);

            return HasWeights
                ? Pick(request.Number)?.Get(covered) ?? Array.Empty<SourceModel>()
                : Streams.SelectMany(stream => stream.Get(covered)).ToArray();
        }

        public override void Dispose()
        {
            _override.Disconnect();
            base.Dispose();
        }
    }
}
