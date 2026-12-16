using System.Collections.Generic;

namespace BlackThunder.UniEngine.Mep
{
    // Lists whose parts know their own place, so that taking one out does not have to search for it.
    internal static class PartList
    {
        public static void AddPart<T>(this List<T> list, T part) where T : MeshPart
        {
            part.Index = list.Count;
            list.Add(part);
        }

        public static void TakePart<T>(this List<T> list, T part) where T : MeshPart
        {
            var last = list[list.Count - 1];
            list[part.Index] = last;
            last.Index = part.Index;
            list.RemoveAt(list.Count - 1);
        }
    }
}
