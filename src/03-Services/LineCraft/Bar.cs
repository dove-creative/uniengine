using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    // The mesh of one bar. It is filled again only when the number of its points is different, or when somebody else
    // changed more of it than positions.
    internal class Bar
    {
        // Front
        public Element Element { get; }

        // Internal
        private readonly List<Vertex[][]> _vertices = new();
        // The Faces along the bar, with the ring and the number in it that each of their corners has.
        private readonly List<(Face Face, int Part, (int Ring, int Index)[] Corners)> _sides = new();
        private readonly List<(Face Face, Vertex[] Ring)> _ends = new();
        private IReadOnlyList<BarPart> _parts = Array.Empty<BarPart>();
        // How the mesh was filled, apart from positions.
        private (Face Face, Vertex[] Corners)[] _faces = Array.Empty<(Face, Vertex[])>();
        private (Edge Edge, bool IsSmooth, Segment Segment)[] _edges = Array.Empty<(Edge, bool, Segment)>();


        // Content --------------------
        // Construction
        public Bar(Element element) => Element = element;

        // Edit
        public void Update(IReadOnlyList<BarPart> parts, int material)
        {
            using (Element.Edit())
            {
                var hasLayout = parts.Count == _parts.Count
                    && parts.Zip(_parts, (part, other) => part.HasLayoutOf(other)).All(isSame => isSame);

                if (hasLayout && IsIntact()) Move(parts);
                else Fill(parts);

                _parts = parts;
                LayTexture();
                foreach (var face in GetFaces()) face.Material = material;
            }
        }

        // Whether nobody else changed more than positions. A Vertex that was added alone is a Poly without an Edge, and
        // Faces between the same Vertices have the same Edges.
        private bool IsIntact() =>
            Element.Polys.All(poly => poly.Edges.Count > 0)
            && Element.Polys.Sum(poly => poly.Faces.Count) == _faces.Length
            && _faces.All(each => !each.Face.IsDisposed
                && each.Face.Element == Element
                && each.Face.Vertices.SequenceEqual(each.Corners))
            && _edges.All(each => each.Edge.IsSmooth == each.IsSmooth && each.Edge.Segment == each.Segment);

        private IEnumerable<Face> GetFaces() => Element.Polys.SelectMany(poly => poly.Faces);

        private void Move(IReadOnlyList<BarPart> parts)
        {
            for (int part = 0; part < parts.Count; part++)
                for (int ring = 0; ring < parts[part].Rings.Count; ring++)
                    for (int i = 0; i < parts[part].Rings[ring].Length; i++)
                        _vertices[part][ring][i].Position = parts[part].Rings[ring][i];
        }

        private void Fill(IReadOnlyList<BarPart> parts)
        {
            // A Poly that lost its last Vertex is still there until the edit ends.
            foreach (var poly in Element.Polys.Where(poly => poly.Vertices.Count > 0).ToArray()) poly.Dispose();
            _vertices.Clear();
            _sides.Clear();
            _ends.Clear();

            foreach (var part in parts)
            {
                var rings = part.Rings.Select(ring => ring.Select(Element.CreateVertex).ToArray()).ToArray();
                _vertices.Add(rings);

                for (int i = 1; i < rings.Length; i++) FillSides(rings, i, part.IsOpen);
                FillEnd(rings[0], part.Triangles.Select(each => (each.A, each.C, each.B)));
                FillEnd(rings[rings.Length - 1], part.Triangles);
                MarkLines(rings, part.IsOpen);
            }

            _faces = GetFaces().Select(face => (face, face.Vertices.ToArray())).ToArray();
            _edges = _faces.SelectMany(each => each.Face.Edges).Distinct()
                .Select(edge => (edge, edge.IsSmooth, edge.Segment)).ToArray();
        }

        // Faces
        private void FillSides(Vertex[][] rings, int ring, bool isOpen)
        {
            for (int i = 0; i < GetSideCount(rings[ring], isOpen); i++)
            {
                var face = Add((ring - 1, i), (ring - 1, i + 1), (ring, i + 1));
                Add((ring - 1, i), (ring, i + 1), (ring, i));
                face.Edges[2].IsSmooth = true;
            }

            Face Add(params (int Ring, int Index)[] corners)
            {
                var vertices = corners
                    .Select(corner => rings[corner.Ring][corner.Index % rings[corner.Ring].Length]).ToArray();
                var face = Element.CreateFace(vertices[0], vertices[1], vertices[2]);
                _sides.Add((face, _vertices.Count - 1, corners));

                return face;
            }
        }

        private void FillEnd(Vertex[] ring, IEnumerable<(int A, int B, int C)> triangles)
        {
            foreach (var (a, b, c) in triangles)
            {
                var face = Element.CreateFace(ring[a], ring[b], ring[c]);
                _ends.Add((face, ring));

                // What does not run along the outline only fills the area.
                foreach (var edge in face.Edges)
                {
                    var distance = Math.Abs(Array.IndexOf(ring, edge.From) - Array.IndexOf(ring, edge.To));
                    edge.IsSmooth = distance != 1 && distance != ring.Length - 1;
                }
            }
        }

        // Along the bar V follows the line and U goes around the section. The ends have the texture on their own plane.
        // It is as large as the bar everywhere.
        private void LayTexture()
        {
            foreach (var (face, part, corners) in _sides)
            {
                var (widths, distances) = (_parts[part].Widths, _parts[part].Distances);
                var vertices = face.Vertices.ToArray();
                for (int i = 0; i < corners.Length; i++)
                    face.SetUV(vertices[i], new Vector2(widths[corners[i].Index], distances[corners[i].Ring]));
            }

            foreach (var (face, ring) in _ends)
            {
                var across = Vector3.Normalize(ring[1].Position - ring[0].Position);
                face.ProjectUV(ring[0].Position, across, Vector3.Cross(face.Normal, across));
            }
        }

        // The lines along the bar and around each ring have a meaning, unlike the diagonals.
        private void MarkLines(Vertex[][] rings, bool isOpen)
        {
            for (int i = 0; i < rings[0].Length; i++) Element.CreateSegment(rings.Select(ring => ring[i]).ToArray());
            foreach (var ring in rings)
                for (int i = 0; i < GetSideCount(ring, isOpen); i++)
                    Element.CreateSegment(ring[i], ring[(i + 1) % ring.Length]);
        }

        private static int GetSideCount(Vertex[] ring, bool isOpen) => isOpen ? ring.Length - 1 : ring.Length;

        // Lifetime
        public void Dispose() => Element.Dispose();
    }
}
