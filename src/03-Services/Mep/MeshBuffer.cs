using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // The arrays a renderer or an ECS takes over: shared vertex data and one index list for each material.
    public class MeshBuffer
    {
        public List<Vector3> Positions { get; } = new();
        public List<Vector3> Normals { get; } = new();
        public List<Vector2> UVs { get; } = new();
        public SortedDictionary<int, List<int>> Indices { get; } = new();


        public void Clear()
        {
            Positions.Clear();
            Normals.Clear();
            UVs.Clear();
            Indices.Clear();
        }
    }
}
