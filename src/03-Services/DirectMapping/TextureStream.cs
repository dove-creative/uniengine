using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    public class TextureStream : Stream<SourceTexture>
    {
        // Content
        internal TextureStream(ITexture provider, Func<int, SourceTexture> get) : base(provider, get) { }
    }
}
