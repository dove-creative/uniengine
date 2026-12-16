using System;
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

            return new ElementData
            {
                Positions = _vertices.Select(vertex => vertex.Position).ToArray(),
                EdgeVertices = _edges.SelectMany(edge => new[] { edge.From.Index, edge.To.Index }).ToArray(),
                SmoothEdges = _edges.Select(edge => edge.IsSmooth).ToArray(),
                PolySizes = _polys.Select(poly => poly.VertexArray.Length).ToArray(),
                PolyVertices = _polys.SelectMany(poly => poly.VertexArray).Select(vertex => vertex.Index).ToArray(),
                PolyUVs = _polys.SelectMany(poly => poly.UVArray).ToArray(),
                Materials = _polys.Select(poly => poly.Material).ToArray(),
            };
        }

        internal Element(Model model, ElementData data) : this(model)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            Require(data.Positions != null && data.EdgeVertices != null && data.SmoothEdges != null
                && data.PolySizes != null && data.PolyVertices != null && data.PolyUVs != null
                && data.Materials != null, "Every array is needed.");
            Require(data.EdgeVertices.Length == data.SmoothEdges.Length * 2, "The Edge arrays differ in length.");
            Require(data.PolySizes.Length == data.Materials.Length, "The Poly arrays differ in length.");
            Require(data.PolySizes.All(size => size >= 3) && data.Materials.All(material => material >= 0),
                "A Poly has too few Vertices or a negative material.");
            Require(data.PolySizes.Sum(size => (long)size) == data.PolyVertices.Length
                && data.PolyVertices.Length == data.PolyUVs.Length, "The corner arrays differ in length.");
            Require(data.EdgeVertices.Concat(data.PolyVertices)
                .All(index => index >= 0 && index < data.Positions.Length), "A Vertex does not exist.");
            Require(data.Positions.All(UniMath.IsFinite) && data.PolyUVs.All(UniMath.IsFinite),
                "Every position and UV must be finite.");

            foreach (var position in data.Positions) Add(_vertices, new Vertex(this, position));

            for (int i = 0; i < data.SmoothEdges.Length; i++)
            {
                var (from, to) = (_vertices[data.EdgeVertices[i * 2]], _vertices[data.EdgeVertices[i * 2 + 1]]);
                Require(from != to && !from.TryGetEdge(to, out _), "Two Edges join the same Vertices.");
                AddEdge(from, to, data.SmoothEdges[i]);
            }

            var start = 0;

            for (int i = 0; i < data.PolySizes.Length; i++)
            {
                var size = data.PolySizes[i];
                var vertices = data.PolyVertices.Skip(start).Take(size).Select(index => _vertices[index]).ToArray();
                var uvs = data.PolyUVs.Skip(start).Take(size).ToArray();
                start += size;

                try { ValidateOutline(vertices); }
                catch (InvalidOperationException exception) { throw Invalid(exception.Message); }
                Connect(Add(_polys, new Poly(this, data.Materials[i])), vertices, uvs);
            }

            Require(_edges.Count == data.SmoothEdges.Length && !_edges.Any(edge => edge.IsUnused),
                "The Edges do not match the Polys.");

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

        // Appearance
        /// <summary>
        /// Makes every Edge smooth whose Polys differ in direction by no more than the angle in degrees,
        /// and every other Edge sharp.
        /// </summary>
        public void Smooth(float degrees)
        {
            if (!(degrees >= 0f && degrees <= 180f)) throw new ArgumentOutOfRangeException(nameof(degrees));
            var limit = MathF.Cos(degrees * MathF.PI / 180f) - 1e-6f;

            using (Edit())
            {
                foreach (var edge in _edges)
                {
                    edge.IsSmooth = !edge.IsBorder
                        && Vector3.Dot(edge.Forward.Normal, edge.Backward.Normal) >= limit;
                }
            }
        }

        /// <summary>
        /// Lays the texture on every Poly along the axes of the Model, from the side the Poly faces most.
        /// One texture covers the given length.
        /// </summary>
        public void ProjectUV(float length)
        {
            if (!(length > 0f) || float.IsInfinity(length)) throw new ArgumentOutOfRangeException(nameof(length));

            using (Edit())
            {
                foreach (var poly in _polys)
                {
                    var normal = poly.Normal;
                    var (x, y, z) = (MathF.Abs(normal.X), MathF.Abs(normal.Y), MathF.Abs(normal.Z));

                    // U runs to the right and V runs up, or away for a floor, as seen from the front of the Poly.
                    var (u, v) = y > x && y > z ? (Vector3.UnitX * MathF.Sign(normal.Y), Vector3.UnitZ)
                        : x > z ? (Vector3.UnitZ * MathF.Sign(normal.X), Vector3.UnitY)
                        : (Vector3.UnitX * (normal.Z > 0f ? -1f : 1f), Vector3.UnitY);

                    poly.ProjectUV(Vector3.Zero, u / length, v / length);
                }
            }
        }
    }
}
