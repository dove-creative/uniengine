using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    public partial class Element
    {
        // Content --------------------
        // Save
        public ElementData Save()
        {
            ThrowIfDisposed();
            if (_depth > 0) throw new InvalidOperationException("An Element cannot be saved during an edit.");

            var vertices = _polys.SelectMany(poly => poly.Vertices).ToArray();
            var edges = _polys.SelectMany(poly => poly.Edges).ToArray();
            var segments = _polys.SelectMany(poly => poly.Segments).Select(segment => segment.Vertices).ToArray();
            var faces = _polys.SelectMany(poly => poly.Faces).ToArray();
            var places = vertices.Select((vertex, i) => (vertex, i)).ToDictionary(pair => pair.vertex, pair => pair.i);

            return new ElementData
            {
                Positions = vertices.Select(vertex => vertex.Position).ToArray(),
                EdgeVertices = GetPlaces(edges.SelectMany(edge => new[] { edge.From, edge.To })),
                SmoothEdges = edges.Select(edge => edge.IsSmooth).ToArray(),
                SegmentSizes = segments.Select(segment => segment.Count).ToArray(),
                SegmentVertices = GetPlaces(segments.SelectMany(segment => segment)),
                FaceVertices = GetPlaces(faces.SelectMany(face => face.VertexArray)),
                FaceUVs = faces.SelectMany(face => face.UVArray).ToArray(),
                Materials = faces.Select(face => face.Material).ToArray(),
            };

            int[] GetPlaces(IEnumerable<Vertex> source) => source.Select(vertex => places[vertex]).ToArray();
        }

        internal Element(Model model, ElementData data) : this(model)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            Require(data.Positions != null && data.EdgeVertices != null && data.SmoothEdges != null
                && data.SegmentSizes != null && data.SegmentVertices != null && data.FaceVertices != null
                && data.FaceUVs != null && data.Materials != null, "Every array is needed.");
            Require(data.EdgeVertices.Length == data.SmoothEdges.Length * 2, "The Edge arrays differ in length.");
            Require(Array.TrueForAll(data.SegmentSizes, size => size >= 2)
                && data.SegmentSizes.Sum(size => (long)size) == data.SegmentVertices.Length,
                "The Segment arrays differ in length.");
            Require(data.FaceVertices.Length == data.Materials.Length * 3
                && data.FaceUVs.Length == data.FaceVertices.Length, "The Face arrays differ in length.");
            Require(Array.TrueForAll(data.Materials, material => material >= 0), "A material is negative.");
            Predicate<int> isThere = index => index >= 0 && index < data.Positions.Length;
            Require(Array.TrueForAll(data.EdgeVertices, isThere) && Array.TrueForAll(data.SegmentVertices, isThere)
                && Array.TrueForAll(data.FaceVertices, isThere), "A Vertex does not exist.");
            Require(Array.TrueForAll(data.Positions, position => UniMath.IsFinite(position))
                && Array.TrueForAll(data.FaceUVs, uv => UniMath.IsFinite(uv)),
                "Every position and UV must be finite.");

            var vertices = CreateVertices(data);

            for (int i = 0; i < data.SmoothEdges.Length; i++)
            {
                var (from, to) = (vertices[data.EdgeVertices[i * 2]], vertices[data.EdgeVertices[i * 2 + 1]]);
                Require(from != to && from.Poly == to.Poly && !from.TryGetEdge(to, out _),
                    "An Edge joins Vertices that are the same, not attached, or joined twice.");
                AddEdge(from, to, data.SmoothEdges[i]);
            }

            for (int i = 0; i < data.Materials.Length; i++)
            {
                var corners = new Vertex[3];
                var uvs = new Vector2[3];
                for (int corner = 0; corner < 3; corner++)
                    (corners[corner], uvs[corner]) = (
                        vertices[data.FaceVertices[i * 3 + corner]], data.FaceUVs[i * 3 + corner]);

                try { ValidateOutline(corners); }
                catch (Exception exception) { throw Invalid(exception.Message); }
                AddFace(corners, data.Materials[i], uvs);
            }

            Require(_polys.Sum(poly => poly.Edges.Count) == data.SmoothEdges.Length
                && !_polys.Any(poly => poly.Edges.Any(edge => edge.IsUnused)), "The Edges do not match the Faces.");
            var start = 0;

            foreach (var size in data.SegmentSizes)
            {
                var line = data.SegmentVertices.Skip(start).Take(size).Select(index => vertices[index]).ToArray();
                start += size;

                try { AddSegment(GetLinks(line)); }
                catch (Exception exception) { throw Invalid(exception.Message); }
            }

            // Nobody can have listened yet, so this is the state later edits are compared with.
            foreach (var part in _marked) part.IsMarked = false;
            _marked.Clear();
            _hasChanged = false;

            static void Require(bool condition, string message)
            {
                if (!condition) throw Invalid(message);
            }

            static ArgumentException Invalid(string message) =>
                new($"The saved Element is broken. {message}", nameof(data));
        }

        // Vertices that Faces attach to each other, directly or over others, go to one Poly.
        private Vertex[] CreateVertices(ElementData data)
        {
            var groups = Enumerable.Range(0, data.Positions.Length).ToArray();

            for (int i = 0; i < data.FaceVertices.Length; i++)
            {
                var (first, second) = (Find(data.FaceVertices[i - i % 3]), Find(data.FaceVertices[i]));
                groups[Math.Max(first, second)] = Math.Min(first, second);
            }

            var polys = new Dictionary<int, Poly>();

            return data.Positions.Select((position, i) =>
            {
                if (!polys.TryGetValue(Find(i), out var poly)) polys.Add(Find(i), poly = AddPoly());
                return Add(poly, new Vertex(position));
            }).ToArray();

            int Find(int i)
            {
                while (groups[i] != i) i = groups[i] = groups[groups[i]];
                return i;
            }
        }

        // Appearance
        /// <summary>
        /// Makes every Edge smooth whose Faces differ in direction by no more than the angle in degrees,
        /// and every other Edge sharp.
        /// </summary>
        public void Smooth(float degrees)
        {
            if (!(degrees >= 0f && degrees <= 180f)) throw new ArgumentOutOfRangeException(nameof(degrees));
            var limit = MathF.Cos(degrees * MathF.PI / 180f) - 1e-6f;

            using (Edit())
            {
                foreach (var edge in _polys.SelectMany(poly => poly.Edges))
                {
                    edge.IsSmooth = !edge.IsBorder
                        && Vector3.Dot(edge.Forward.Normal, edge.Backward.Normal) >= limit;
                }
            }
        }

        /// <summary>
        /// Lays the texture on every Face along the axes of the Model, from the side the Face faces most.
        /// One texture covers the given length.
        /// </summary>
        public void ProjectUV(float length)
        {
            if (!(length > 0f) || float.IsInfinity(length)) throw new ArgumentOutOfRangeException(nameof(length));

            using (Edit())
            {
                foreach (var face in _polys.SelectMany(poly => poly.Faces))
                {
                    var normal = face.Normal;
                    var (x, y, z) = (MathF.Abs(normal.X), MathF.Abs(normal.Y), MathF.Abs(normal.Z));

                    // U runs to the right and V runs up, or away for a floor, as seen from the front of the Face.
                    var (u, v) = y > x && y > z ? (Vector3.UnitX * MathF.Sign(normal.Y), Vector3.UnitZ)
                        : x > z ? (Vector3.UnitZ * MathF.Sign(normal.X), Vector3.UnitY)
                        : (Vector3.UnitX * (normal.Z > 0f ? -1f : 1f), Vector3.UnitY);

                    face.ProjectUV(Vector3.Zero, u / length, v / length);
                }
            }
        }
    }
}
