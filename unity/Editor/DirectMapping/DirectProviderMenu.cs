using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    internal static class DirectProviderMenu
    {
        // Copies of an object have its number and show the same. The first one in the hierarchy keeps it, so nothing
        // that was there before looks different. Objects that ask for something else do not matter to each other, and
        // the levels of a place belong together.
        [MenuItem("Tools/UniEngine/Direct Mapping/Renew Duplicate Numbers")]
        private static void RenewDuplicateNumbers()
        {
            var numbers = new HashSet<(Guid, int)>();
            var providers = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                .Where(scene => scene.isLoaded).SelectMany(scene => scene.GetRootGameObjects())
                .SelectMany(root => root.GetComponentsInChildren<DirectProvider>(true));
            foreach (var place in GetPlaces(providers.ToArray()))
            {
                var (id, number) = (place[0].Id, place[0].Number);
                if (numbers.Add((id, number))) continue;

                number = DirectProvider.CreateNumber();
                numbers.Add((id, number));
                foreach (var provider in place)
                {
                    Undo.RecordObject(provider, "Renew Duplicate Numbers");
                    provider.Number = number;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(provider);
                }
            }
        }

        // Objects under one LODGroup that only differ in their level are one place. An LODGroup of a whole house can
        // have copies too, so the second object with the same level begins another place.
        private static IEnumerable<DirectProvider[]> GetPlaces(DirectProvider[] providers)
        {
            var counts = new Dictionary<(Component, Guid, int, int), int>();
            return providers.GroupBy(provider =>
            {
                var group = provider.GetComponentInParent<LODGroup>(true);
                var owner = group ? group : (Component)provider;
                var kind = (owner, provider.Id, provider.Number, provider.Level);
                counts.TryGetValue(kind, out var count);
                counts[kind] = count + 1;

                return (owner, provider.Id, provider.Number, count);
            }).Select(place => place.ToArray());
        }
    }
}
