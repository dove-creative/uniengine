namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides a texture for each place. Whoever receives it cannot tell whether it is the only one or was picked.
    /// </summary>
    public interface ITexture : IProvider
    {
        TextureStream TextureStream { get; }

        /// <summary>
        /// The texture for the place with this number at this level, or null when there is none. 0 is the nearest
        /// level.
        /// </summary>
        SourceTexture Get(int number, int level = 0);
    }
}
