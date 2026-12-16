using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    public class Vertex : PolyPart
    {
        // Front
        public Vector3 Position
        {
            get => _position;
            set
            {
                ThrowIfDisposed();
                if (!UniMath.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
                if (_position == value) return;

                using (Element.Edit())
                {
                    _position = value;
                    Element.Mark(this);
                }
            }
        }
        public IReadOnlyList<Edge> Edges => EdgeList;
        public IReadOnlyList<Face> Faces => EdgeList.SelectMany(edge => edge.Faces).Distinct().ToArray();

        // Internal
        internal List<Edge> EdgeList { get; } = new();
        private Vector3 _position;


        // Content --------------------
        // Construction
        internal Vertex(Vector3 position) => _position = position;

        // Query
        public bool TryGetEdge(Vertex other, out Edge edge)
        {
            foreach (var candidate in EdgeList)
            {
                if (other == this || (candidate.From != other && candidate.To != other)) continue;
                edge = candidate;
                return true;
            }

            edge = null;
            return false;
        }

        // Edit
        public void Move(Vector3 offset) => Position += offset;

        /// <summary>
        /// Takes the given Faces off this Vertex and gives them a new one at the same position.
        /// </summary>
        public Vertex Split(params Face[] faces) => Element.SplitVertex(this, faces);
        /// <summary>
        /// Joins another Vertex to this one, which keeps its position. Edges that come to lie on each other are joined.
        /// </summary>
        public void Merge(Vertex other) => Element.MergeVertices(this, other);

        /// <summary>
        /// Removes every Face that uses this Vertex.
        /// </summary>
        public override void Dispose()
        {
            if (!IsDisposed) Element.Remove(this);
        }
    }
}
