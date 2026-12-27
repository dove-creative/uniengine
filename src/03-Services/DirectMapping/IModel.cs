using System.Collections.Generic;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Provides the models for each place. Whoever receives them cannot tell whether they come from one object or a
    /// group.
    /// </summary>
    public interface IModel : IProvider
    {
        ModelStream ModelStream { get; }

        /// <summary>
        /// All models that stand together at the place with this number, each with its texture for the same level. 0 is
        /// the nearest level. Empty when there are none.
        /// </summary>
        IReadOnlyList<SourceModel> Get(int number, int level = 0);
    }
}
