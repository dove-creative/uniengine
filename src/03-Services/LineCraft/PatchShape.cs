using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    // Where the mesh of a sheet is.
    internal class PatchShape
    {
        // Front
        public static PatchShape Empty { get; } = new();
        public IReadOnlyList<(Vector3 Position, Vector2 UV)> Points { get; protected set; }
            = Array.Empty<(Vector3 Position, Vector2 UV)>();
        public IReadOnlyList<(int A, int B, int C)> Triangles { get; protected set; }
            = Array.Empty<(int A, int B, int C)>();


        // Content
        protected PatchShape() { }
        public PatchShape(
            IReadOnlyList<(Vector3 Position, Vector2 UV)> points, IReadOnlyList<(int A, int B, int C)> triangles) =>
            (Points, Triangles) = (points, triangles);
    }
}
