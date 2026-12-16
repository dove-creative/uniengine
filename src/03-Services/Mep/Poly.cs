using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    // A polygon with three or more Vertices, in clockwise order as seen from its front (X right, Y up, Z forward).
    public class Poly : MeshPart
    {
        // Front
        public IReadOnlyList<Vertex> Vertices => VertexArray;
        /// <summary>
        /// Edges[i] joins Vertices[i] and the next Vertex.
        /// </summary>
        public IReadOnlyList<Edge> Edges => EdgeArray;
        /// <summary>
        /// UVs[i] belongs to Vertices[i] in this Poly only, so the Polys around a Vertex can have different ones.
        /// </summary>
        public IReadOnlyList<Vector2> UVs => UVArray;
        public int Material
        {
            get => _material;
            set
            {
                ThrowIfDisposed();
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
                if (_material == value) return;

                using (Element.Edit())
                {
                    _material = value;
                    Element.Mark(this);
                }
            }
        }
        public Vector3 Center =>
            VertexArray.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex.Position) / VertexArray.Length;
        public Vector3 Normal
        {
            get
            {
                var area = AreaVector;
                return area.LengthSquared() > 1e-16f ? Vector3.Normalize(area) : Vector3.Zero;
            }
        }

        // Internal
        // The arrays are replaced and never written to, so they can be read while the Poly is edited.
        internal Vertex[] VertexArray { get; set; } = Array.Empty<Vertex>();
        internal Edge[] EdgeArray { get; set; } = Array.Empty<Edge>();
        internal Vector2[] UVArray { get; set; } = Array.Empty<Vector2>();
        internal override bool HasChanged => IsMarked || VertexArray.Any(vertex => vertex.IsMarked);
        // Points to the front; its length is the area.
        private Vector3 AreaVector
        {
            get
            {
                var origin = VertexArray[0].Position;
                var sum = Vector3.Zero;

                for (int i = 1; i < VertexArray.Length - 1; i++)
                {
                    sum += Vector3.Cross(
                        VertexArray[i].Position - origin,
                        VertexArray[i + 1].Position - origin);
                }

                return sum / 2f;
            }
        }
        private int _material;


        // Content --------------------
        // Construction
        internal Poly(Element element, int material) : base(element) => _material = material;

        // Query
        /// <summary>
        /// Splits the Poly into triangles. Fails when its outline crosses itself or has no area.
        /// </summary>
        public bool TryGetFaces(List<Face> faces) => Triangulator.TrySplit(this, faces);

        internal int IndexOf(Vertex vertex) => Array.IndexOf(VertexArray, vertex);

        // Edit
        public void Move(Vector3 offset)
        {
            ThrowIfDisposed();

            using (Element.Edit())
            {
                foreach (var vertex in VertexArray) vertex.Position += offset;
            }
        }

        /// <summary>
        /// Cuts this Poly between two of its Vertices. This Poly keeps the side that runs on from the first
        /// to the second, and the returned Poly gets the rest.
        /// </summary>
        public Poly Split(Vertex first, Vertex second) => Element.SplitPoly(this, first, second);
        /// <summary>
        /// Removes the Edges between this Poly and the other, and takes over the rest of its outline.
        /// </summary>
        public void Merge(Poly other) => Element.MergePolys(this, other);

        public override void Dispose()
        {
            if (!IsDisposed) Element.Remove(this);
        }

        // UV
        public void SetUV(Vertex vertex, Vector2 uv)
        {
            ThrowIfDisposed();
            if (!UniMath.IsFinite(uv)) throw new ArgumentOutOfRangeException(nameof(uv));
            var index = IndexOf(vertex);
            if (index < 0) throw new ArgumentException("The Vertex is not in this Poly.", nameof(vertex));

            var uvs = (Vector2[])UVArray.Clone();
            uvs[index] = uv;
            SetUVs(uvs);
        }

        /// <summary>
        /// Lays the texture on a plane. Its U and V grow by one along each unit of the given directions.
        /// </summary>
        public void ProjectUV(Vector3 origin, Vector3 u, Vector3 v)
        {
            ThrowIfDisposed();
            var uvs = VertexArray.Select(vertex => vertex.Position - origin)
                .Select(offset => new Vector2(Vector3.Dot(offset, u), Vector3.Dot(offset, v))).ToArray();
            if (!uvs.All(UniMath.IsFinite)) throw new ArgumentException("The plane must be finite.");

            SetUVs(uvs);
        }

        private void SetUVs(Vector2[] uvs)
        {
            if (UVArray.SequenceEqual(uvs)) return;

            using (Element.Edit())
            {
                UVArray = uvs;
                Element.Mark(this);
            }
        }
    }
}
