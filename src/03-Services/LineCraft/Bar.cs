using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    // The mesh of one bar. It is filled again only when the number of its points is different.
    internal class Bar
    {
        // Front
        public Element Element { get; }

        // Internal
        private readonly List<Vertex[][]> _vertices = new();
        private IReadOnlyList<BarPart> _parts = Array.Empty<BarPart>();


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

                if (hasLayout) Move(parts);
                else Fill(parts);

                _parts = parts;
                foreach (var face in Element.Polys.SelectMany(poly => poly.Faces)) face.Material = material;
            }
        }

        private void Move(IReadOnlyList<BarPart> parts)
        {
            for (int part = 0; part < parts.Count; part++)
                for (int ring = 0; ring < parts[part].Rings.Count; ring++)
                    for (int i = 0; i < parts[part].Rings[ring].Length; i++)
                        _vertices[part][ring][i].Position = parts[part].Rings[ring][i];
        }

        private void Fill(IReadOnlyList<BarPart> parts)
        {
            foreach (var poly in Element.Polys.ToArray()) poly.Dispose();
            _vertices.Clear();

            foreach (var part in parts)
            {
                var rings = part.Rings.Select(ring => ring.Select(Element.CreateVertex).ToArray()).ToArray();
                _vertices.Add(rings);

                for (int i = 1; i < rings.Length; i++) FillSides(rings[i - 1], rings[i]);
                FillEnd(rings[0], part.Triangles.Select(each => (each.A, each.C, each.B)));
                FillEnd(rings[rings.Length - 1], part.Triangles);
                MarkLines(rings);
            }
        }

        // Faces
        private void FillSides(Vertex[] from, Vertex[] to)
        {
            for (int i = 0; i < from.Length; i++)
            {
                var next = (i + 1) % from.Length;
                var face = Element.CreateFace(from[i], from[next], to[next]);
                Element.CreateFace(from[i], to[next], to[i]);
                face.Edges[2].IsSmooth = true;
            }
        }

        private void FillEnd(Vertex[] ring, IEnumerable<(int A, int B, int C)> triangles)
        {
            foreach (var (a, b, c) in triangles)
            {
                var face = Element.CreateFace(ring[a], ring[b], ring[c]);

                // What does not run along the outline only fills the area.
                foreach (var edge in face.Edges)
                {
                    var distance = Math.Abs(Array.IndexOf(ring, edge.From) - Array.IndexOf(ring, edge.To));
                    edge.IsSmooth = distance != 1 && distance != ring.Length - 1;
                }
            }
        }

        // The lines along the bar and around each ring have a meaning, unlike the diagonals.
        private void MarkLines(Vertex[][] rings)
        {
            for (int i = 0; i < rings[0].Length; i++) Element.CreateSegment(rings.Select(ring => ring[i]).ToArray());
            foreach (var ring in rings)
                for (int i = 0; i < ring.Length; i++) Element.CreateSegment(ring[i], ring[(i + 1) % ring.Length]);
        }

        // Lifetime
        public void Dispose() => Element.Dispose();
    }
}
