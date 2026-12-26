namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Picks one of several textures for each place. Without weights, all of them are picked equally often.
    /// </summary>
    public class SubjectTexture : Subject<SourceTexture>, ITexture
    {
        // Front
        public TextureStream TextureStream { get; }

        // Internal
        private protected override StreamNode Node => TextureStream.Node;


        // Content
        public SubjectTexture(int? seed = null) : base(seed) =>
            TextureStream = new TextureStream(this, number => Pick(number)?.Get(number));

        public SourceTexture Get(int number) => TextureStream.Get(number);
    }
}
