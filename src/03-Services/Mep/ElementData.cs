using System;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // A saved Element as plain arrays, for the time nobody edits it. Parts are referred to by their Index.
    public class ElementData
    {
        // Vertices
        public Vector3[] Positions { get; set; } = Array.Empty<Vector3>();

        // Edges, where EdgeVertices holds From and To of each
        public int[] EdgeVertices { get; set; } = Array.Empty<int>();
        public bool[] SmoothEdges { get; set; } = Array.Empty<bool>();

        // Polys, where PolyVertices and PolyUVs hold the corners of all Polys one after another
        public int[] PolySizes { get; set; } = Array.Empty<int>();
        public int[] PolyVertices { get; set; } = Array.Empty<int>();
        public Vector2[] PolyUVs { get; set; } = Array.Empty<Vector2>();
        public int[] Materials { get; set; } = Array.Empty<int>();
    }
}
