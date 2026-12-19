using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    // Divides what is inside of an outline into triangles that go around like the outline does.
    internal static class Filling
    {
        public static bool TryFill(IEnumerable<Vector3> outline, out (int A, int B, int C)[] triangles)
        {
            var element = new Model().CreateElement();
            var vertices = outline.Select(element.CreateVertex).ToArray();
            var isFilled = element.TryCreateFaces(vertices, out var faces);

            triangles = faces.Select(face => (
                Array.IndexOf(vertices, face.Vertices[0]),
                Array.IndexOf(vertices, face.Vertices[1]),
                Array.IndexOf(vertices, face.Vertices[2]))).ToArray();
            return isFilled;
        }
    }
}
