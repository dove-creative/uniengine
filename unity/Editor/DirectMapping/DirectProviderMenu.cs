using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.SceneManagement;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    internal static class DirectProviderMenu
    {
        // Copies of an object have its number and show the same. The first one in the hierarchy keeps it, so nothing
        // that was there before looks different. Objects that ask for something else do not matter to each other.
        [MenuItem("Tools/UniEngine/Direct Mapping/Renew Duplicate Numbers")]
        private static void RenewDuplicateNumbers()
        {
            var numbers = new HashSet<(Guid, int)>();
            var providers = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                .Where(scene => scene.isLoaded).SelectMany(scene => scene.GetRootGameObjects())
                .SelectMany(root => root.GetComponentsInChildren<DirectProvider>(true));
            foreach (var provider in providers.ToArray())
            {
                if (numbers.Add((provider.Id, provider.Number))) continue;

                Undo.RecordObject(provider, "Renew Duplicate Numbers");
                provider.Number = DirectProvider.CreateNumber();
                numbers.Add((provider.Id, provider.Number));
                PrefabUtility.RecordPrefabInstancePropertyModifications(provider);
            }
        }
    }
}
