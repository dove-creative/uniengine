using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides another texture for each level, such as the pictures for a near model and for a simple one, whose UV is
    /// not the same.
    /// </summary>
    public class LodTexture : LodProvider<SourceTexture>, ITexture
    {
        // Front
        public TextureStream TextureStream { get; }

        // Internal
        private protected override StreamNode Node => TextureStream.Node;


        // Content
        public LodTexture(DirectMappingSpace space, Guid? id = null, string name = null, string file = null)
            : base(space, id, name, file)
        {
            TextureStream = new TextureStream(this, PickLevel);
            Join();
        }

        public SourceTexture Get(int number, int level = 0) => TextureStream.Get(number, level);
    }
}
