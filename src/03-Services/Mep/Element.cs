using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    // One mesh of connected Vertices, Edges, and Polys. Polys that came apart stay in one Element until it is split.
    public partial class Element : MeshObject
    {
        // Front
        public Model Model { get; }
        public IReadOnlyList<Vertex> Vertices => _vertices;
        public IReadOnlyList<Edge> Edges => _edges;
        public IReadOnlyList<Poly> Polys => _polys;

        // Internal --------------------
        // Parts
        private readonly List<Vertex> _vertices = new();
        private readonly List<Edge> _edges = new();
        private readonly List<Poly> _polys = new();

        // Edit
        private readonly List<MeshPart> _observed = new();
        private readonly List<MeshPart> _marked = new();
        private readonly List<MeshPart> _removed = new();
        private readonly HashSet<Edge> _unused = new();
        private bool _hasChanged;
        private bool _isReporting;
        private int _depth;


        // Content --------------------
        // Construction
        internal Element(Model model) => Model = model;

        public Vertex CreateVertex(Vector3 position)
        {
            if (!UniMath.IsFinite(position)) throw new ArgumentOutOfRangeException(nameof(position));

            using (Edit())
            {
                return Add(_vertices, new Vertex(this, position));
            }
        }

        /// <summary>
        /// Creates a Poly on Vertices of this Element. Edges that already join them are shared.
        /// </summary>
        public Poly CreatePoly(params Vertex[] vertices)
        {
            using (Edit())
            {
                ValidateOutline(vertices);

                var poly = Add(_polys, new Poly(this, 0));
                Connect(poly, vertices.ToArray(), new Vector2[vertices.Length]);

                return poly;
            }
        }
        public Poly CreatePoly(params Vector3[] positions)
        {
            if (positions == null) throw new ArgumentNullException(nameof(positions));
            if (positions.Length < 3) throw new ArgumentException("A Poly needs three Vertices.", nameof(positions));
            if (!positions.All(UniMath.IsFinite)) throw new ArgumentOutOfRangeException(nameof(positions));

            using (Edit())
            {
                return CreatePoly(positions.Select(CreateVertex).ToArray());
            }
        }

        // Edit
        /// <summary>
        /// Groups edits until the returned scope is disposed, so that their Shape is reported once.
        /// Vertices and Edges that no Poly uses any more are removed when the outermost scope ends.
        /// </summary>
        public IDisposable Edit()
        {
            ThrowIfDisposed();
            Model.ThrowIfBusy();
            if (_isReporting)
                throw new InvalidOperationException("An Element cannot be edited while it is reporting a change.");

            _depth++;
            Model.BeginEdit();
            return new EditScope(this);
        }

        private class EditScope : IDisposable
        {
            private Element _element;

            public EditScope(Element element) => _element = element;

            public void Dispose()
            {
                var element = _element;
                _element = null;
                element?.EndEdit();
            }
        }

        private void EndEdit()
        {
            if (_depth == 1) RemoveUnused();
            if (_hasChanged) Model.MarkChanged();
            _depth--;

            try
            {
                if (_depth == 0 && _hasChanged) ReportShape();
            }
            finally
            {
                Model.EndEdit();
            }
        }

        internal void Mark(MeshPart part)
        {
            _hasChanged = true;
            if (part.IsMarked) return;

            part.IsMarked = true;
            _marked.Add(part);
        }

        // Report
        internal void Observe(MeshPart part) => _observed.Add(part);

        private void ReportShape()
        {
            // A part can have moved to another Element since it was marked, which then looks after it.
            _observed.RemoveAll(part => part.IsDisposed || part.Element != this);
            var changed = _observed.Where(part => part.HasChanged).ToArray();
            var removed = _removed.ToArray();

            foreach (var edge in changed.OfType<Edge>()) edge.KeepNormal();
            foreach (var part in _marked.Where(part => part.Element == this)) part.IsMarked = false;
            _marked.Clear();
            _removed.Clear();
            _hasChanged = false;

            Tell(() =>
            {
                foreach (var part in removed) part.ReleaseListeners();
                foreach (var part in changed) part.Report(MeshEvents.Shape);
                Report(MeshEvents.Shape);
            });
        }

        // Listeners follow this Element, so it has to stay as it is until all of them have heard of the change.
        private void Tell(Action report)
        {
            _isReporting = true;
            try { report(); }
            finally { _isReporting = false; }
        }

        // Parts
        private T Add<T>(List<T> list, T part) where T : MeshPart
        {
            part.Index = list.Count;
            list.Add(part);
            _hasChanged = true;

            return part;
        }

        private void Take<T>(List<T> list, T part) where T : MeshPart
        {
            var last = list[list.Count - 1];
            list[part.Index] = last;
            last.Index = part.Index;
            list.RemoveAt(list.Count - 1);
            _hasChanged = true;
        }

        private void Discard<T>(List<T> list, T part) where T : MeshPart
        {
            Take(list, part);
            part.IsDisposed = true;
            if (part.IsObserved) _removed.Add(part);
        }

        internal void Remove(MeshPart part)
        {
            using (Edit())
            {
                var polys = part switch
                {
                    Vertex vertex => vertex.Polys,
                    Edge edge => edge.Polys,
                    _ => new[] { (Poly)part },
                };

                foreach (var poly in polys)
                {
                    Disconnect(poly);
                    Discard(_polys, poly);
                }

                // A Vertex that no Poly has used yet has nothing else to take it away.
                if (part is Vertex { EdgeList: { Count: 0 } } unused) Discard(_vertices, unused);
            }
        }

        private void RemoveUnused()
        {
            foreach (var edge in _unused)
            {
                if (edge.IsDisposed || !edge.IsUnused) continue;

                Discard(_edges, edge);
                RemoveEnd(edge.From);
                RemoveEnd(edge.To);

                void RemoveEnd(Vertex vertex)
                {
                    vertex.EdgeList.Remove(edge);
                    if (vertex.EdgeList.Count == 0) Discard(_vertices, vertex);
                }
            }

            _unused.Clear();
        }

        // Connections
        private void Connect(Poly poly, Vertex[] vertices, Vector2[] uvs)
        {
            var edges = new Edge[vertices.Length];

            for (int i = 0; i < vertices.Length; i++)
            {
                var (from, to) = (vertices[i], vertices[(i + 1) % vertices.Length]);
                if (!from.TryGetEdge(to, out var edge)) edge = AddEdge(from, to, false);

                SetSide(edge, from, poly);
                edges[i] = edge;
            }

            (poly.VertexArray, poly.EdgeArray, poly.UVArray) = (vertices, edges, uvs);
            Mark(poly);
        }

        // Its Edges stay until the edit ends, so that the same edit can put another Poly on them.
        private void Disconnect(Poly poly)
        {
            for (int i = 0; i < poly.EdgeArray.Length; i++)
            {
                SetSide(poly.EdgeArray[i], poly.VertexArray[i], null);
                _unused.Add(poly.EdgeArray[i]);
            }
        }

        private Edge AddEdge(Vertex from, Vertex to, bool isSmooth)
        {
            var edge = Add(_edges, new Edge(this, from, to, isSmooth));
            from.EdgeList.Add(edge);
            to.EdgeList.Add(edge);

            return edge;
        }

        private static void SetSide(Edge edge, Vertex from, Poly poly)
        {
            if (edge.From == from) edge.Forward = poly;
            else edge.Backward = poly;
        }

        private static bool IsTaken(Edge edge, Vertex from) =>
            (edge.From == from ? edge.Forward : edge.Backward) != null;

        private void ValidateOutline(Vertex[] vertices)
        {
            if (vertices == null) throw new ArgumentNullException(nameof(vertices));
            if (vertices.Length < 3) throw new ArgumentException("A Poly needs three Vertices.", nameof(vertices));
            foreach (var vertex in vertices) ValidatePart(vertex, nameof(vertices));
            if (vertices.Distinct().Count() != vertices.Length)
                throw new ArgumentException("A Poly cannot use a Vertex twice.", nameof(vertices));

            for (int i = 0; i < vertices.Length; i++)
            {
                var (from, to) = (vertices[i], vertices[(i + 1) % vertices.Length]);
                if (from.TryGetEdge(to, out var edge) && IsTaken(edge, from)) throw TooManyPolys();
            }
        }

        private void ValidatePart(MeshPart part, string name)
        {
            if (part == null) throw new ArgumentNullException(name);
            if (part.IsDisposed) throw new ObjectDisposedException(part.GetType().Name);
            if (part.Element != this) throw new ArgumentException("The part must belong to the same Element.", name);
        }

        private static InvalidOperationException TooManyPolys() => new(
            "An Edge already has a Poly on this side. Two Polys share an Edge in opposite directions.");

        // Output
        /// <summary>
        /// Adds this Element to a buffer. Fails without touching the buffer when a Poly cannot be split into faces.
        /// </summary>
        public bool TryWriteTo(MeshBuffer buffer) => MeshWriter.TryWrite(new[] { this }, buffer);

        // Lifetime
        public override void Dispose()
        {
            if (IsDisposed) return;
            if (_depth > 0 || _isReporting || Model.IsReporting)
                throw new InvalidOperationException("An Element cannot be disposed during an edit or a report.");

            Model.BeginEdit();
            try
            {
                IsDisposed = true;
                foreach (var part in _vertices.Cast<MeshPart>().Concat(_edges).Concat(_polys)) part.IsDisposed = true;
                Model.Remove(this);

                foreach (var part in _observed.Where(part => part.Element == this).ToArray()) part.ReleaseListeners();
                ReleaseListeners();
            }
            finally
            {
                Model.EndEdit();
            }
        }
    }
}
