using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // Writes one Poly after another into a buffer. What it keeps for one of them is used again for the next.
    internal class MeshWriter
    {
        // Internal --------------------
        private readonly MeshBuffer _buffer;
        private (int Material, List<int> Indices)? _last;

        // Of the Poly
        // Three for each Face, as soon as they are known.
        private Vector3?[] _normals = Array.Empty<Vector3?>();
        // The corner of each Vertex that was written last, or -1. Corners that look the same are written once.
        private int[] _written = Array.Empty<int>();
        // For each corner that was written, the one of the same Vertex before it.
        private readonly List<int> _before = new();
        private int _start;
        private readonly List<Face> _fan = new();


        // Content --------------------
        private MeshWriter(MeshBuffer buffer) => _buffer = buffer;

        public static void Write(IReadOnlyList<Element> elements, MeshBuffer buffer)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            foreach (var element in elements) element.ThrowIfDisposed();

            var writer = new MeshWriter(buffer);
            foreach (var element in elements)
                foreach (var poly in element.Polys) writer.Write(poly);
        }

        private void Write(Poly poly)
        {
            var (vertices, faces) = (poly.Vertices.Count, poly.Faces.Count);
            if (_normals.Length < faces * 3) _normals = new Vector3?[faces * 3];
            else Array.Clear(_normals, 0, faces * 3);
            if (_written.Length < vertices) _written = new int[vertices];
            Array.Fill(_written, -1, 0, vertices);
            _before.Clear();
            _start = _buffer.Positions.Count;

            for (int i = 0; i < faces; i++)
            {
                var face = poly.Faces[i];
                var indices = GetIndices(face.Material);
                for (int corner = 0; corner < 3; corner++) indices.Add(Write(face, corner));
            }
        }

        private List<int> GetIndices(int material)
        {
            if (_last is { } last && last.Material == material) return last.Indices;
            if (!_buffer.Indices.TryGetValue(material, out var indices))
                _buffer.Indices.Add(material, indices = new List<int>());
            _last = (material, indices);

            return indices;
        }

        private int Write(Face face, int corner)
        {
            var (vertex, normal, uv) = (face.VertexArray[corner], GetNormal(face, corner), face.UVArray[corner]);
            for (int i = _written[vertex.Index]; i >= 0; i = _before[i - _start])
                if (_buffer.Normals[i].Equals(normal) && _buffer.UVs[i].Equals(uv)) return i;

            var index = _buffer.Positions.Count;
            _before.Add(_written[vertex.Index]);
            _written[vertex.Index] = index;
            _buffer.Positions.Add(vertex.Position);
            _buffer.Normals.Add(normal);
            _buffer.UVs.Add(uv);

            return index;
        }

        // Normals --------------------
        // Goes around the Vertex in both ways until a sharp Edge, and blends the Faces on the way by their angle.
        private Vector3 GetNormal(Face face, int corner)
        {
            if (_normals[face.Index * 3 + corner] is { } known) return known;

            var vertex = face.VertexArray[corner];
            _fan.Clear();
            _fan.Add(face);
            if (!AddUntilSharp(vertex, face.EdgeArray[corner]))
                AddUntilSharp(vertex, face.EdgeArray[(corner + 2) % 3]);

            // The sum depends on the order a little, and that cannot be the one in which the Faces are written.
            _fan.Sort((a, b) => a.Index.CompareTo(b.Index));
            var sum = Vector3.Zero;
            foreach (var each in _fan) sum += GetWeight(each, vertex);
            if (!(sum.LengthSquared() > 1e-12f)) return face.Normal;

            // All of them have the same one.
            var normal = Vector3.Normalize(sum);
            foreach (var each in _fan) _normals[each.Index * 3 + each.IndexOf(vertex)] = normal;
            return normal;
        }

        // True when the way around the Vertex was closed, so that going the other way would add everything twice.
        private bool AddUntilSharp(Vertex vertex, Edge edge)
        {
            var (first, current) = (_fan[0], _fan[0]);

            while (edge.IsSmooth && !edge.IsBorder)
            {
                current = edge.GetOther(current);
                if (current == first) return true;

                _fan.Add(current);
                edge = current.GetOtherEdge(vertex, edge);
            }

            return false;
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
