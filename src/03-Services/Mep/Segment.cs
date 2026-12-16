using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    // A line with a meaning, such as one side of a window. It stays one Segment however many Edges it is made of,
    // until it is split itself.
    public class Segment : PolyPart
    {
        // Front
        public Vertex From => Links[0].Start;
        public Vertex To => Links[Links.Length - 1].End;
        /// <summary>
        /// The pieces in order. Each of them can run the other way than the Segment.
        /// </summary>
        public IReadOnlyList<Edge> Edges => Links.Select(link => link.Edge).ToArray();
        /// <summary>
        /// Every Vertex from From to To. They are the same one when the Segment is closed.
        /// </summary>
        public IReadOnlyList<Vertex> Vertices => Links.Select(link => link.Start).Append(To).ToArray();

        // Internal
        // The array is replaced and never written to, so it can be read while the Segment is edited.
        internal Link[] Links { get; set; } = Array.Empty<Link>();
        internal override bool HasChanged =>
            IsMarked || Links.Any(link => link.Edge.IsMarked || link.Start.IsMarked || link.End.IsMarked)
            || _reportedNormals.Length != Links.Length
            || Links.Where((link, i) => !_reportedNormals[i].Is(link.Edge.Normal)).Any();
        private Vector3[] _reportedNormals = Array.Empty<Vector3>();

        // One Edge, and whether the Segment runs along it From -> To.
        internal readonly struct Link
        {
            public Edge Edge { get; }
            public bool IsForward { get; }
            public Vertex Start => IsForward ? Edge.From : Edge.To;
            public Vertex End => IsForward ? Edge.To : Edge.From;


            public Link(Edge edge, bool isForward) => (Edge, IsForward) = (edge, isForward);
        }


        // Content --------------------
        // Construction
        internal Segment() { }

        // Edit
        public void Move(Vector3 offset)
        {
            ThrowIfDisposed();

            using (Element.Edit())
            {
                foreach (var vertex in Vertices.Distinct()) vertex.Position += offset;
            }
        }

        /// <summary>
        /// Ends this Segment at a Vertex between its ends. The returned Segment runs from there to the old To.
        /// </summary>
        public Segment Split(Vertex vertex) => Element.SplitSegment(this, vertex);
        /// <summary>
        /// Takes over the Edges of a Segment that has an end in common with this one.
        /// </summary>
        public void Merge(Segment other) => Element.MergeSegments(this, other);

        /// <summary>
        /// Removes the Segment alone. Its Edges stay.
        /// </summary>
        public override void Dispose()
        {
            if (!IsDisposed) Element.Remove(this);
        }

        // Internal
        internal override void Remember() => _reportedNormals = Links.Select(link => link.Edge.Normal).ToArray();
    }
}
