using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniEngine.Samples.Mep
{
    internal record WallData(ElementData Element, int[] Corners, int[] Sides);

    // A closed box with a window in its front. The window has a Segment along each of its four sides, which stays
    // the same one however many points are added to it.
    internal class Wall
    {
        // Front
        public const int Material = 0;
        public const int GlassMaterial = 1;
        public Element Element { get; }
        public IReadOnlyList<Segment> Sides => _sides;

        // Internal
        private const float MinArea = 1e-5f;
        // The corners of the front, in the same order as the sides of the window.
        private readonly Vertex[] _corners;
        private readonly Segment[] _sides;


        // Content --------------------
        // Construction
        public Wall(Model model, float width, float height, float thickness, float margin)
        {
            Element = model.CreateElement();

            using (Element.Edit())
            {
                _corners = CreateCorners(0f, 0f);
                var back = CreateCorners(0f, thickness);
                var window = CreateCorners(margin, 0f);

                for (int i = 0; i < 4; i++)
                    Element.CreateFaces(_corners[(i + 1) % 4], _corners[i], back[i], back[(i + 1) % 4]);
                Element.CreateFaces(back.Reverse().ToArray());

                Fill(window, GlassMaterial);
                _sides = window.Select((corner, i) => Element.CreateSegment(corner, window[(i + 1) % 4])).ToArray();
                if (!TryFillBorder()) throw new ArgumentException("The wall has no room for the window.");
            }

            Vertex[] CreateCorners(float inset, float z) => new[]
            {
                Element.CreateVertex(new Vector3(inset, inset, z)),
                Element.CreateVertex(new Vector3(inset, height - inset, z)),
                Element.CreateVertex(new Vector3(width - inset, height - inset, z)),
                Element.CreateVertex(new Vector3(width - inset, inset, z)),
            };
        }

        public Wall(Model model, WallData data)
        {
            Element = model.CreateElement(data.Element);
            _corners = data.Corners.Select(index => Element.Polys[0].Vertices[index]).ToArray();
            _sides = data.Sides.Select(index => Element.Polys[0].Segments[index]).ToArray();
        }

        public WallData Save() => new(
            Element.Save(),
            _corners.Select(corner => corner.Index).ToArray(),
            _sides.Select(side => side.Index).ToArray());

        // Window
        // Every point around the window once.
        public Vertex[] GetOutline() => _sides.SelectMany(side => side.Vertices.SkipLast(1)).ToArray();

        // The four corners are the ends of the sides, so only points in between were added.
        public bool IsAddedPoint(Vertex vertex) =>
            _sides.Any(side => side.Vertices.Skip(1).SkipLast(1).Contains(vertex));

        // Adding and removing return false when the wall has no room. The front is left unfinished then.
        public bool TryAddPoint(Edge edge, float rate)
        {
            using (Element.Edit())
            {
                edge.Split(rate);
                return TryRepairFront();
            }
        }

        public bool TryRemovePoint(Vertex vertex)
        {
            if (!IsAddedPoint(vertex)) throw new ArgumentException("A corner cannot be removed.", nameof(vertex));
            var edges = vertex.Edges.Where(edge => edge.Segment != null).ToArray();

            using (Element.Edit())
            {
                // Inner Edges on both sides of the line could end up on each other, so the front makes way first.
                ClearFront();
                edges[0].Merge(edges[1]);
                return TryFillFront();
            }
        }

        // Returns false when the window has no room there, and leaves everything as it was.
        public bool TryPlace(IReadOnlyList<Vertex> vertices, IReadOnlyList<Vector3> positions)
        {
            var restore = RememberFront();

            using (Element.Edit())
            {
                for (int i = 0; i < vertices.Count; i++) vertices[i].Position = positions[i];
                if (TryRepairFront()) return true;

                restore();
                return false;
            }
        }

        // Front
        private IEnumerable<Face> GetFront() => GetOutline().Concat(_corners).SelectMany(vertex => vertex.Faces)
            .Distinct().Where(face => face.Vertices.All(vertex => vertex.Position.Z == 0f));

        // Puts the points of the window and the Faces of the front back to how they are now.
        public Action RememberFront()
        {
            var points = GetOutline().Select(vertex => (vertex, vertex.Position)).ToArray();
            var faces = GetFront().Select(face =>
                (face.Vertices, face.Material, Smooth: face.Edges.Select(edge => edge.IsSmooth).ToArray())).ToArray();

            return () =>
            {
                using (Element.Edit())
                {
                    ClearFront();
                    foreach (var (vertex, position) in points) vertex.Position = position;

                    foreach (var (vertices, material, smooth) in faces)
                    {
                        var face = Element.CreateFace(vertices[0], vertices[1], vertices[2]);
                        face.Material = material;
                        for (int i = 0; i < 3; i++) face.Edges[i].IsSmooth = smooth[i];
                    }
                }
            };
        }

        // Moving a point can turn the Faces around it over, so the front is filled again when it has to be.
        private bool TryRepairFront()
        {
            if (GetFront().All(IsSound)) return true;

            ClearFront();
            return TryFillFront();
        }

        // Vertices and Edges without a Face are only removed when the edit ends, and by then they are used again.
        private void ClearFront()
        {
            foreach (var face in GetFront().ToArray()) face.Dispose();
        }

        private bool TryFillFront() => TryFill(GetOutline(), GlassMaterial) && TryFillBorder();

        private bool TryFillBorder()
        {
            for (int i = 0; i < 4; i++)
            {
                var outline = _sides[i].Vertices.Reverse().Prepend(_corners[(i + 1) % 4]).Prepend(_corners[i]);
                if (!TryFill(outline.ToArray(), Material)) return false;
            }

            return true;
        }

        private void Fill(Vertex[] outline, int material)
        {
            if (!TryFill(outline, material)) throw new ArgumentException("The outline cannot be filled.");
        }

        private bool TryFill(Vertex[] outline, int material)
        {
            if (!Element.TryCreateFaces(outline, out var faces)) return false;

            foreach (var face in faces) face.Material = material;
            return faces.All(IsSound);
        }

        // A Face that looks at the back was turned over. One with next to no area leaves no room to go on.
        private static bool IsSound(Face face)
        {
            var origin = face.Vertices[0].Position;
            return Vector3.Cross(face.Vertices[1].Position - origin, face.Vertices[2].Position - origin).Z < -MinArea;
        }
    }
}
