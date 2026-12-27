using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    public class TextureStream : Stream<SourceTexture>
    {
        // Content
        internal TextureStream(ITexture provider, Func<StreamRequest, SourceTexture> get) : base(provider, get) { }
    }
}
