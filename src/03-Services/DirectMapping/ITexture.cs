namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides a texture for each place. Whoever receives it cannot tell whether it is the only one or was picked.
    /// </summary>
    public interface ITexture : IProvider
    {
        TextureStream TextureStream { get; }

        /// <summary>
        /// The texture for the place with this number, or null when there is none.
        /// </summary>
        SourceTexture Get(int number);
    }
}
