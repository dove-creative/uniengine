using U = UnityEngine;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    /// <summary>
    /// Finds what the paths of Direct Mapping stand for. Files of other people can name any path, so only look where
    /// everyone may look.
    /// </summary>
    public interface IAssetFinder
    {
        /// <summary>
        /// The prefab, or the part of one, whose meshes are used. Null when there is none.
        /// </summary>
        U.GameObject FindModel(string path);

        /// <summary>
        /// Null when there is none.
        /// </summary>
        U.Texture FindTexture(string path);
    }
}
