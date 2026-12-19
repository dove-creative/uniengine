using System;
using System.Linq;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    // The mesh of one sheet. Like a Bar it is filled again only when its points or triangles are others, or when
    // somebody else changed more of it than positions.
    internal class Patch
    {
        // Front
        public Element Element { get; }

        // Internal
        private PatchShape _shape = PatchShape.Empty;
        private Vertex[] _vertices = Array.Empty<Vertex>();
        private Face[] _faces = Array.Empty<Face>();


        // Content
        public Patch(Element element) => Element = element;

        public void Update(PatchShape shape, int material)
        {
            using (Element.Edit())
            {
                var hasLayout = shape.Points.Count == _shape.Points.Count
                    && shape.Triangles.SequenceEqual(_shape.Triangles);

                if (hasLayout && IsIntact()) Move(shape);
                else Fill(shape);

                _shape = shape;
                LayTexture();
                foreach (var face in _faces) face.Material = material;
            }
        }

        private bool IsIntact() =>
            Element.Polys.All(poly => poly.Edges.Count > 0)
            && Element.Polys.Sum(poly => poly.Faces.Count) == _faces.Length
            && _faces.Select((face, i) => (Face: face, Corners: GetCorners(_shape, i))).All(each =>
                !each.Face.IsDisposed
                && each.Face.Element == Element
                && each.Face.Vertices.SequenceEqual(each.Corners.Select(corner => _vertices[corner]))
                && each.Face.Edges.All(edge => edge.IsSmooth));

        private void Move(PatchShape shape)
        {
            for (int i = 0; i < _vertices.Length; i++) _vertices[i].Position = shape.Points[i].Position;
        }

        private void Fill(PatchShape shape)
        {
            // A Poly that lost its last Vertex is still there until the edit ends.
            foreach (var poly in Element.Polys.Where(poly => poly.Vertices.Count > 0).ToArray()) poly.Dispose();

            _vertices = shape.Points.Select(point => Element.CreateVertex(point.Position)).ToArray();
            _faces = shape.Triangles
                .Select(each => Element.CreateFace(_vertices[each.A], _vertices[each.B], _vertices[each.C])).ToArray();

            // The sheet goes on smoothly between its triangles.
            foreach (var edge in _faces.SelectMany(face => face.Edges)) edge.IsSmooth = true;
        }

        private void LayTexture()
        {
            for (int i = 0; i < _faces.Length; i++)
                foreach (var corner in GetCorners(_shape, i))
                    _faces[i].SetUV(_vertices[corner], _shape.Points[corner].UV);
        }

        private static int[] GetCorners(PatchShape shape, int triangle)
        {
            var (a, b, c) = shape.Triangles[triangle];
            return new[] { a, b, c };
        }
    }
}
