using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides another model for each level, such as a window with a frame and a glass from near, and a simple one
    /// from far. It belongs inside of a group that picks windows, so that a place keeps its window at every level.
    /// </summary>
    public class LodModel : LodProvider<IReadOnlyList<SourceModel>>, IModel
    {
        // Front
        public ModelStream ModelStream { get; }

        // Internal
        private protected override StreamNode Node => ModelStream.Node;


        // Content
        public LodModel(DirectMappingSpace space, Guid? id = null, string name = null, string file = null)
            : base(space, id, name, file)
        {
            ModelStream = new ModelStream(this, request => PickLevel(request) ?? Array.Empty<SourceModel>());
            Join();
        }

        public IReadOnlyList<SourceModel> Get(int number, int level = 0) => ModelStream.Get(number, level);
    }
}
