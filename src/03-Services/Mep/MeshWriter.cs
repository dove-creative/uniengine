using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    internal static class MeshWriter
    {
        public static void Write(IReadOnlyList<Element> elements, MeshBuffer buffer)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            foreach (var element in elements) element.ThrowIfDisposed();

            // Corners that look the same are written once.
            var written = new Dictionary<(Vertex, Vector3, Vector2), int>();

            foreach (var face in elements.SelectMany(element => element.Polys).SelectMany(poly => poly.Faces))
            {
                if (!buffer.Indices.TryGetValue(face.Material, out var indices))
                    buffer.Indices.Add(face.Material, indices = new List<int>());

                for (int i = 0; i < 3; i++)
                {
                    var corner = (face.VertexArray[i], GetNormal(face, i), face.UVArray[i]);

                    if (!written.TryGetValue(corner, out var index))
                    {
                        written.Add(corner, index = buffer.Positions.Count);
                        buffer.Positions.Add(corner.Item1.Position);
                        buffer.Normals.Add(corner.Item2);
                        buffer.UVs.Add(corner.Item3);
                    }

                    indices.Add(index);
                }
            }
        }

        // Goes around the Vertex in both ways until a sharp Edge, and blends the Faces on the way by their angle.
        private static Vector3 GetNormal(Face face, int index)
        {
            var vertex = face.VertexArray[index];
            var faces = new List<Face> { face };

            if (!AddUntilSharp(face.EdgeArray[index])) AddUntilSharp(face.EdgeArray[(index + 2) % 3]);

            // Every Face on the way has to get exactly the same sum, so the order cannot depend on where it began.
            faces.Sort((a, b) => a.Index.CompareTo(b.Index));
            var sum = Vector3.Zero;
            foreach (var each in faces) sum += GetWeight(each, vertex);

            return sum.LengthSquared() > 1e-12f ? Vector3.Normalize(sum) : face.Normal;

            // True when the way around the Vertex was closed, so that going the other way would add everything twice.
            bool AddUntilSharp(Edge edge)
            {
                var current = face;

                while (edge.IsSmooth && !edge.IsBorder)
                {
                    current = edge.GetOther(current);
                    if (current == face) return true;

                    faces.Add(current);
                    edge = current.GetOtherEdge(vertex, edge);
                }

                return false;
            }
        }

        private static Vector3 GetWeight(Face face, Vertex vertex)
        {
            var (vertices, index) = (face.VertexArray, face.IndexOf(vertex));
            var before = vertices[(index + 2) % 3].Position - vertex.Position;
            var after = vertices[(index + 1) % 3].Position - vertex.Position;
            var length = before.Length() * after.Length();
            if (length < 1e-12f) return Vector3.Zero;

            return face.Normal * MathF.Acos(Math.Clamp(Vector3.Dot(before, after) / length, -1f, 1f));
        }
    }
}
