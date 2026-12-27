namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// What is asked for on its way to the providers. The textures that groups lay over their models go along, because
    /// only the way down knows at which level each model is in the end.
    /// </summary>
    internal readonly struct StreamRequest
    {
        // Front
        public int Number { get; }
        public int Level { get; }

        // Internal
        private readonly Cover _cover;

        // From the innermost group to the outermost one
        private class Cover
        {
            public TextureStream Stream;
            public Cover Outer;
        }


        // Content
        public StreamRequest(int number, int level) : this(number, level, null) { }
        private StreamRequest(int number, int level, Cover cover) => (Number, Level, _cover) = (number, level, cover);

        public StreamRequest At(int level) => new(Number, level, _cover);
        public StreamRequest CoverWith(TextureStream texture) =>
            texture == null ? this : new(Number, Level, new Cover { Stream = texture, Outer = _cover });

        /// <summary>
        /// The texture of the outermost group that has one for this place, or null.
        /// </summary>
        public SourceTexture GetCover()
        {
            SourceTexture texture = null;
            for (var each = _cover; each != null; each = each.Outer) texture = each.Stream.Get(this) ?? texture;

            return texture;
        }
    }
}
