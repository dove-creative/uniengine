using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    // Joins two Vertices. At most two Polys share it, and they run along it in opposite directions.
    public class Edge : MeshPart
    {
        // Front
        public Vertex From { get; internal set; }
        public Vertex To { get; internal set; }
        public IReadOnlyList<Poly> Polys => new[] { Forward, Backward }.Where(poly => poly != null).ToArray();
        public bool IsBorder => Forward == null || Backward == null;
        public Vector3 Center => (From.Position + To.Position) / 2f;
        /// <summary>
        /// The direction the Polys of this Edge face together.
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
        // The Poly that runs From -> To, and the one that runs back.
        internal Poly Forward { get; set; }
        internal Poly Backward { get; set; }
        internal bool IsUnused => Forward == null && Backward == null;
        internal override bool HasChanged =>
            IsMarked || From.IsMarked || To.IsMarked || !_reportedNormal.Is(Normal);
        private bool _isSmooth;
        private Vector3 _reportedNormal;


        // Content --------------------
        // Construction
        internal Edge(Element element, Vertex from, Vertex to, bool isSmooth) : base(element)
        {
            (From, To) = (from, to);
            _isSmooth = isSmooth;
        }

        // Query
        public Poly GetOther(Poly poly)
        {
            if (poly != null && poly == Forward) return Backward;
            if (poly != null && poly == Backward) return Forward;
            throw new ArgumentException("The Poly does not use this Edge.", nameof(poly));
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
        /// Adds a Vertex on this Edge. This Edge keeps the side of From, so its new To is the added Vertex,
        /// and the returned Edge runs from there to the old To.
        /// </summary>
        public Edge Split(float rate = 0.5f) => Element.SplitEdge(this, rate);
        /// <summary>
        /// Removes the Vertex between this Edge and the other, and reaches over to the far end of the other.
        /// </summary>
        public void Merge(Edge other) => Element.MergeEdges(this, other);

        /// <summary>
        /// Removes every Poly that uses this Edge.
        /// </summary>
        public override void Dispose()
        {
            if (!IsDisposed) Element.Remove(this);
        }

        // Internal
        private protected override void OnObserved()
        {
            _reportedNormal = Normal;
            base.OnObserved();
        }

        internal void KeepNormal() => _reportedNormal = Normal;
    }
}
