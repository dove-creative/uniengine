using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    internal static class MeshWriter
    {
        public static bool TryWrite(IReadOnlyList<Element> elements, MeshBuffer buffer)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            foreach (var element in elements) element.ThrowIfDisposed();

            var faces = new List<Face>();
            var counts = new List<(Poly Poly, int Count)>();

            foreach (var element in elements)
            {
                foreach (var poly in element.Polys)
                {
                    var start = faces.Count;
                    if (!poly.TryGetFaces(faces)) return false;
                    counts.Add((poly, faces.Count - start));
                }
            }

            // Corners that look the same are written once.
            var written = new Dictionary<(Vertex, Vector3, Vector2), int>();
            var corners = new Dictionary<Vertex, int>();
            var next = 0;

            foreach (var (poly, count) in counts)
            {
                corners.Clear();

                for (int i = 0; i < poly.VertexArray.Length; i++)
                {
                    var corner = (poly.VertexArray[i], GetNormal(poly, i), poly.UVArray[i]);

                    if (!written.TryGetValue(corner, out var index))
                    {
                        written.Add(corner, index = buffer.Positions.Count);
                        buffer.Positions.Add(corner.Item1.Position);
                        buffer.Normals.Add(corner.Item2);
                        buffer.UVs.Add(corner.Item3);
                    }

                    corners.Add(corner.Item1, index);
                }

                if (!buffer.Indices.TryGetValue(poly.Material, out var indices))
                    buffer.Indices.Add(poly.Material, indices = new List<int>());

                for (int i = 0; i < count; i++)
                {
                    var face = faces[next++];
                    indices.Add(corners[face.A]);
                    indices.Add(corners[face.B]);
                    indices.Add(corners[face.C]);
                }
            }

            return true;
        }

        // Goes around the Vertex in both ways until a sharp Edge, and blends the Polys on the way by their angle.
        private static Vector3 GetNormal(Poly poly, int index)
        {
            var vertex = poly.VertexArray[index];
            var edges = poly.EdgeArray;
            var polys = new List<Poly> { poly };

            if (!AddUntilSharp(edges[index])) AddUntilSharp(edges[(index + edges.Length - 1) % edges.Length]);

            // Every Poly on the way has to get exactly the same sum, so the order cannot depend on where it began.
            polys.Sort((a, b) => a.Index.CompareTo(b.Index));
            var sum = Vector3.Zero;
            foreach (var each in polys) sum += GetWeight(each, vertex);

            return sum.LengthSquared() > 1e-12f ? Vector3.Normalize(sum) : poly.Normal;

            // True when the way around the Vertex was closed, so that going the other way would add everything twice.
            bool AddUntilSharp(Edge edge)
            {
                var current = poly;

                while (edge.IsSmooth && !edge.IsBorder)
                {
                    current = edge.GetOther(current);
                    if (current == poly) return true;

                    polys.Add(current);
                    edge = GetNextEdge(current, vertex, edge);
                }

                return false;
            }
        }

        private static Edge GetNextEdge(Poly poly, Vertex vertex, Edge edge)
        {
            var index = poly.IndexOf(vertex);
            var next = poly.EdgeArray[index];
            return next == edge ? poly.EdgeArray[(index + poly.EdgeArray.Length - 1) % poly.EdgeArray.Length] : next;
        }

        private static Vector3 GetWeight(Poly poly, Vertex vertex)
        {
            var (vertices, index) = (poly.VertexArray, poly.IndexOf(vertex));
            var before = vertices[(index + vertices.Length - 1) % vertices.Length].Position - vertex.Position;
            var after = vertices[(index + 1) % vertices.Length].Position - vertex.Position;
            var length = before.Length() * after.Length();
            if (length < 1e-12f) return Vector3.Zero;

            return poly.Normal * MathF.Acos(Math.Clamp(Vector3.Dot(before, after) / length, -1f, 1f));
        }
    }
}
