using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    // A triangle. Its Vertices are in clockwise order as seen from its front (X right, Y up, Z forward).
    public class Face : PolyPart
    {
        // Front
        public IReadOnlyList<Vertex> Vertices => VertexArray;
        /// <summary>
        /// Edges[i] joins Vertices[i] and the next Vertex.
        /// </summary>
        public IReadOnlyList<Edge> Edges => EdgeArray;
        /// <summary>
        /// UVs[i] belongs to Vertices[i] in this Face only, so the Faces around a Vertex can have different ones.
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
        public Vector3 Center => (VertexArray[0].Position + VertexArray[1].Position + VertexArray[2].Position) / 3f;
        /// <summary>
        /// The direction of the front. Zero when the Face has no area.
        /// </summary>
        public Vector3 Normal
        {
            get
            {
                var origin = VertexArray[0].Position;
                var cross = Vector3.Cross(VertexArray[1].Position - origin, VertexArray[2].Position - origin);
                return cross.LengthSquared() > 1e-16f ? Vector3.Normalize(cross) : Vector3.Zero;
            }
        }

        // Internal
        // The arrays are replaced and never written to, so they can be read while the Face is edited.
        internal Vertex[] VertexArray { get; set; }
        internal Edge[] EdgeArray { get; set; } = new Edge[3];
        internal Vector2[] UVArray { get; set; } = new Vector2[3];
        internal override bool HasChanged => IsMarked || VertexArray.Any(vertex => vertex.IsMarked);
        private int _material;


        // Content --------------------
        // Construction
        internal Face(Vertex[] vertices, int material) => (VertexArray, _material) = (vertices, material);

        // Query
        internal int IndexOf(Vertex vertex) => Array.IndexOf(VertexArray, vertex);

        // A Face has two Edges at each of its Vertices.
        internal Edge GetOtherEdge(Vertex vertex, Edge edge)
        {
            var index = IndexOf(vertex);
            return EdgeArray[index] == edge ? EdgeArray[(index + 2) % 3] : EdgeArray[index];
        }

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
        /// Removes the Face, and the Vertices and Edges that no other Face uses.
        /// </summary>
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
            if (index < 0) throw new ArgumentException("The Vertex is not in this Face.", nameof(vertex));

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
