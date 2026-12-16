using System;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // A saved Element as plain arrays, for the time nobody edits it. The parts of all Polys follow one another,
    // and Vertices are referred to by their place in Positions.
    public class ElementData
    {
        // Vertices
        public Vector3[] Positions { get; set; } = Array.Empty<Vector3>();

        // Edges, where EdgeVertices holds From and To of each
        public int[] EdgeVertices { get; set; } = Array.Empty<int>();
        public bool[] SmoothEdges { get; set; } = Array.Empty<bool>();

        // Segments, where SegmentVertices holds every Vertex of each from its start to its end
        public int[] SegmentSizes { get; set; } = Array.Empty<int>();
        public int[] SegmentVertices { get; set; } = Array.Empty<int>();

        // Faces, where FaceVertices and FaceUVs hold three corners of each
        public int[] FaceVertices { get; set; } = Array.Empty<int>();
        public Vector2[] FaceUVs { get; set; } = Array.Empty<Vector2>();
        public int[] Materials { get; set; } = Array.Empty<int>();
    }
}
