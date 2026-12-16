using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    // One side of a Face. At most two Faces share it, and they run along it in opposite directions.
    public class Edge : PolyPart
    {
        // Front
        public Vertex From { get; internal set; }
        public Vertex To { get; internal set; }
        public IReadOnlyList<Face> Faces => new[] { Forward, Backward }.Where(face => face != null).ToArray();
        /// <summary>
        /// The line this Edge is a piece of. Null for an Edge that only fills an area, such as a diagonal.
        /// </summary>
        public Segment Segment { get; internal set; }
        public bool IsBorder => Forward == null || Backward == null;
        public Vector3 Center => (From.Position + To.Position) / 2f;
        /// <summary>
        /// The direction the Faces of this Edge face together.
        /// </summary>
        public Vector3 Normal
        {
            get
            {
                var sum = (Forward?.Normal ?? Vector3.Zero) + (Backward?.Normal ?? Vector3.Zero);
                return sum.LengthSquared() > 1e-12f ? Vector3.Normalize(sum) : Vector3.Zero;
            }
        }
        /// <summary>
        /// Whether light runs over this Edge without a crease.
        /// </summary>
        public bool IsSmooth
        {
            get => _isSmooth;
            set
            {
                ThrowIfDisposed();
                if (_isSmooth == value) return;

                using (Element.Edit())
                {
                    _isSmooth = value;
                    Element.Mark(this);
                }
            }
        }

        // Internal
        // The Face that runs From -> To, and the one that runs back.
        internal Face Forward { get; set; }
        internal Face Backward { get; set; }
        internal bool IsUnused => Forward == null && Backward == null;
        internal override bool HasChanged =>
            IsMarked || From.IsMarked || To.IsMarked || !_reportedNormal.Is(Normal);
        private bool _isSmooth;
        private Vector3 _reportedNormal;


        // Content --------------------
        // Construction
        internal Edge(Vertex from, Vertex to, bool isSmooth)
        {
            (From, To) = (from, to);
            _isSmooth = isSmooth;
        }

        // Query
        public Face GetOther(Face face)
        {
            if (face != null && face == Forward) return Backward;
            if (face != null && face == Backward) return Forward;
            throw new ArgumentException("The Face does not use this Edge.", nameof(face));
        }
        public Vertex GetOther(Vertex vertex)
        {
            if (vertex != null && vertex == From) return To;
            if (vertex != null && vertex == To) return From;
            throw new ArgumentException("The Vertex is not an end of this Edge.", nameof(vertex));
        }
        /// <summary>
        /// The place on this Edge that is nearest to a position, between From, which is 0, and To, which is 1.
        /// </summary>
        public float GetRate(Vector3 position)
        {
            var line = To.Position - From.Position;
            var length = line.LengthSquared();
            return length > 0f ? Math.Clamp(Vector3.Dot(position - From.Position, line) / length, 0f, 1f) : 0f;
        }

        internal Face GetSide(Vertex from) => From == from ? Forward : Backward;
        internal void SetSide(Vertex from, Face face)
        {
            if (From == from) Forward = face;
            else Backward = face;
        }

        // Edit
        public void Move(Vector3 offset)
        {
            ThrowIfDisposed();

            using (Element.Edit())
            {
                From.Position += offset;
                To.Position += offset;
            }
        }

        /// <summary>
        /// Adds a Vertex on this Edge and cuts the Faces beside it there. This Edge keeps the side of From, so its
        /// new To is the added Vertex, and the returned Edge runs from there to the old To.
        /// </summary>
        public Edge Split(float rate = 0.5f) => Element.SplitEdge(this, rate);
        /// <summary>
        /// Removes the Vertex between this Edge and the other, and reaches over to the far end of the other.
        /// </summary>
        public void Merge(Edge other) => Element.MergeEdges(this, other);

        /// <summary>
        /// Removes every Face that uses this Edge.
        /// </summary>
        public override void Dispose()
        {
            if (!IsDisposed) Element.Remove(this);
        }

        // Internal
        internal override void Remember() => _reportedNormal = Normal;
    }
}
