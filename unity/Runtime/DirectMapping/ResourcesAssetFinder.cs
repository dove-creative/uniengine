using System.IO;
using System.Linq;
using U = UnityEngine;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    /// <summary>
    /// Finds assets in the Resources folders. A path may have the extension of its file, and a name after # stands for
    /// one part in it, such as window.fbx#glass.
    /// </summary>
    public class ResourcesAssetFinder : IAssetFinder
    {
        // Content
        public U.GameObject FindModel(string path)
        {
            var mark = path.LastIndexOf('#');
            var model = Load<U.GameObject>(mark < 0 ? path : path.Substring(0, mark));
            if (mark < 0 || !model) return model;

            var name = path.Substring(mark + 1);
            var part = model.GetComponentsInChildren<U.Transform>(true).FirstOrDefault(each => each.name == name);
            return part ? part.gameObject : null;
        }

        public U.Texture FindTexture(string path) => Load<U.Texture>(path);

        // Resources knows its assets without their extensions.
        private T Load<T>(string path) where T : U.Object => U.Resources.Load<T>(Path.ChangeExtension(path, null));
    }
}
