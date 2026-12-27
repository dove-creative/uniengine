using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.DirectMapping
{
    public class ModelStream : Stream<IReadOnlyList<SourceModel>>
    {
        // Content
        internal ModelStream(IModel provider, Func<StreamRequest, IReadOnlyList<SourceModel>> get)
            : base(provider, get) { }
    }
}
