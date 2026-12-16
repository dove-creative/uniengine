using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // Everything that is attached to each other. What shares a Vertex is in one Poly, so two Polys become one when
    // they are joined, and a Poly becomes several when it comes apart.
    public class Poly : MeshPart
    {
        // Front
        public override Element Element => Owner;
        public IReadOnlyList<Vertex> Vertices => _vertices;
        /// <summary>
        /// The lines that have a meaning. Edges that only fill an area are in none of them.
        /// </summary>
        public IReadOnlyList<Segment> Segments => _segments;
        /// <summary>
        /// The sides of all Faces, with or without a Segment.
        /// </summary>
        public IReadOnlyList<Edge> Edges => _edges;
        public IReadOnlyList<Face> Faces => _faces;

        // Internal
        internal Element Owner { get; set; }
        internal IEnumerable<PolyPart> Parts => _vertices.Concat<PolyPart>(_edges).Concat(_segments).Concat(_faces);
        private readonly List<Vertex> _vertices = new();
        private readonly List<Segment> _segments = new();
        private readonly List<Edge> _edges = new();
        private readonly List<Face> _faces = new();


        // Content --------------------
        // Construction
        internal Poly(Element owner) => Owner = owner;

        // Parts
        internal void Add(PolyPart part)
        {
            part.Poly = this;
            if (part is Vertex vertex) _vertices.AddPart(vertex);
            else if (part is Edge edge) _edges.AddPart(edge);
            else if (part is Segment segment) _segments.AddPart(segment);
            else _faces.AddPart((Face)part);
        }

        internal void Take(PolyPart part)
        {
            if (part is Vertex vertex) _vertices.TakePart(vertex);
            else if (part is Edge edge) _edges.TakePart(edge);
            else if (part is Segment segment) _segments.TakePart(segment);
            else _faces.TakePart((Face)part);
        }

        // Edit
        public void Move(Vector3 offset)
        {
            ThrowIfDisposed();

            using (Element.Edit())
            {
                foreach (var vertex in _vertices) vertex.Position += offset;
            }
        }

        /// <summary>
        /// Takes the given Faces off and returns them as a new Poly. Only Vertices and Edges that the rest still uses
        /// are copied.
        /// </summary>
        public Poly Split(params Face[] faces) => Element.SplitPoly(this, faces);
        /// <summary>
        /// Attaches another Poly by joining the Vertices that are no farther apart than the distance.
        /// </summary>
        public void Merge(Poly other, float distance = 1e-4f) => Element.MergePolys(this, other, distance);

        public override void Dispose()
        {
            if (!IsDisposed) Element.Remove(this);
        }
    }
}
