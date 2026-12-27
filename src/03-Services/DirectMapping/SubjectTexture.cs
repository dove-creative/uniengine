using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Picks one of several textures for each place. Without weights, all of them are picked equally often.
    /// </summary>
    public class SubjectTexture : SubjectProvider<SourceTexture>, ITexture
    {
        // Front
        public TextureStream TextureStream { get; }

        // Internal
        private protected override StreamNode Node => TextureStream.Node;


        // Content
        public SubjectTexture(
            DirectMappingSpace space,
            int? seed = null,
            Guid? id = null,
            string name = null,
            string file = null) : base(space, seed, id, name, file)
        {
            TextureStream = new TextureStream(this, request => Pick(request.Number)?.Get(request));
            Join();
        }

        public SourceTexture Get(int number, int level = 0) => TextureStream.Get(number, level);
    }
}
