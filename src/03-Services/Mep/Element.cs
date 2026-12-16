using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Mep
{
    // One layer of a Model, such as a wall or the frame on it. It holds any number of Polys.
    public partial class Element : MeshObject
    {
        // Front
        public Model Model { get; }
        public IReadOnlyList<Poly> Polys => _polys;

        // Internal
        private readonly List<Poly> _polys = new();
        private readonly List<MeshPart> _observed = new();
        private readonly List<MeshPart> _marked = new();
        private readonly List<MeshPart> _removed = new();
        private readonly List<(MeshObject Target, MeshChange Change)> _reports = new();
        private bool _hasChanged;
        private bool _isReporting;
        private int _depth;


        // Content --------------------
        // Construction
        internal Element(Model model) => Model = model;

        /// <summary>
        /// Creates a Vertex that is a Poly of its own until a Face uses it.
        /// </summary>
        public Vertex CreateVertex(Vector3 position)
        {
            if (!UniMath.IsFinite(position)) throw new ArgumentOutOfRangeException(nameof(position));

            using (Edit())
            {
                return Add(AddPoly(), new Vertex(position));
            }
        }

        /// <summary>
        /// Creates a Face on Vertices of this Element. Edges that already join them are shared. The Vertices can
        /// still be at the same place and be moved later.
        /// </summary>
        public Face CreateFace(Vertex a, Vertex b, Vertex c)
        {
            using (Edit())
            {
                var outline = new[] { a, b, c };
                ValidateOutline(outline);
                var face = AddFaces(outline, new[] { (0, 1, 2) })[0];
                TellReports();

                return face;
            }
        }

        /// <summary>
        /// Fills an outline with Faces. The Edges it adds inside are smooth and belong to no Segment.
        /// </summary>
        public Face[] CreateFaces(params Vertex[] outline) =>
            TryCreateFaces(outline, out var faces) ? faces : throw CannotFill();

        /// <summary>
        /// Fills an outline with Faces. Fails without a change when the outline crosses itself or has no area.
        /// </summary>
        public bool TryCreateFaces(IReadOnlyList<Vertex> outline, out Face[] faces)
        {
            using (Edit())
            {
                ValidateOutline(outline);
                var positions = outline.Select(vertex => vertex.Position).ToArray();

                if (!Triangulator.TrySplit(positions, IsFree, out var triangles))
                {
                    faces = Array.Empty<Face>();
                    return false;
                }

                faces = AddFaces(outline, triangles);
                TellReports();

                return true;

                // Two Faces will run along the Edge between these Vertices.
                bool IsFree(int from, int to) => !outline[from].TryGetEdge(outline[to], out var edge) || edge.IsUnused;
            }
        }

        private Face[] AddFaces(IReadOnlyList<Vertex> outline, IEnumerable<(int A, int B, int C)> triangles)
        {
            // The largest Poly stays, since it is the one somebody is most likely to follow.
            var polys = outline.Select(vertex => vertex.Poly).Distinct().ToArray();
            var kept = polys.OrderByDescending(poly => poly.Faces.Count).First();
            foreach (var poly in polys) Join(kept, poly);

            var faces = triangles
                .Select(each => AddFace(new[] { outline[each.A], outline[each.B], outline[each.C] }, 0)).ToArray();
            var sides = outline.Select((vertex, i) => GetEdge(vertex, outline[(i + 1) % outline.Count])).ToArray();
            foreach (var edge in faces.SelectMany(face => face.EdgeArray).Except(sides))
                if (edge.Segment == null) edge.IsSmooth = true;

            return faces;
        }

        /// <summary>
        /// Creates a Segment along Edges that already join the given Vertices one after another.
        /// </summary>
        public Segment CreateSegment(params Vertex[] vertices)
        {
            using (Edit())
            {
                if (vertices == null) throw new ArgumentNullException(nameof(vertices));
                if (vertices.Length < 2)
                    throw new ArgumentException("A Segment needs two Vertices.", nameof(vertices));
                foreach (var vertex in vertices) ValidatePart(vertex, nameof(vertices));

                return AddSegment(GetLinks(vertices));
            }
        }

        private static Segment.Link[] GetLinks(Vertex[] vertices)
        {
            var links = new Segment.Link[vertices.Length - 1];

            for (int i = 0; i < links.Length; i++)
            {
                if (!vertices[i].TryGetEdge(vertices[i + 1], out var edge))
                    throw new ArgumentException("An Edge has to join the Vertices.", nameof(vertices));
                if (edge.Segment != null || links.Take(i).Any(link => link.Edge == edge))
                    throw new InvalidOperationException("The Edge already belongs to a Segment.");

                links[i] = new Segment.Link(edge, edge.From == vertices[i]);
            }

            return links;
        }

        /// <summary>
        /// Creates a Poly that fills an outline, with a Segment along each side. Segments[i] joins Vertices[i]
        /// and the next Vertex.
        /// </summary>
        public Poly CreatePoly(params Vector3[] outline)
        {
            if (outline == null) throw new ArgumentNullException(nameof(outline));
            if (outline.Length < 3) throw TooFewVertices(nameof(outline));
            if (!outline.All(UniMath.IsFinite)) throw new ArgumentOutOfRangeException(nameof(outline));
            if (!Triangulator.TrySplit(outline, (_, _) => true, out var triangles)) throw CannotFill();

            using (Edit())
            {
                var poly = AddPoly();
                var vertices = outline.Select(position => Add(poly, new Vertex(position))).ToArray();
                AddFaces(vertices, triangles);
                for (int i = 0; i < vertices.Length; i++)
                    CreateSegment(vertices[i], vertices[(i + 1) % vertices.Length]);

                return poly;
            }
        }

        // Edit
        /// <summary>
        /// Groups edits until the returned scope is disposed, so that their Shape is reported once.
        /// When the outermost scope ends, Vertices and Edges that no Face uses any more are removed,
        /// and what came apart is divided into Polys. Until then Faces can be removed, the lines between them edited,
        /// and the gap filled again. Splitting or merging whole Polys or Elements cleans up right away.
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
            try
            {
                if (_depth == 1) Settle();
            }
            finally
            {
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
        }

        // Whatever is in a Poly is a part of its shape.
        internal void Mark(MeshPart part)
        {
            _hasChanged = true;
            Follow(part);
            if (part is PolyPart { Poly: { } poly }) Mark(poly);
            if (part.IsMarked) return;

            part.IsMarked = true;
            _marked.Add(part);
        }

        // Searches of the Model have to know. A restored Element is made outside of an edit, and followed as a whole
        // once it turned out to be complete.
        private void Follow(MeshPart part)
        {
            if (_depth > 0) Model.Follow(part);
        }

        // Report
        internal void Observe(MeshPart part) => _observed.Add(part);

        // Reports wait until the edit that caused them is complete.
        private void Note(MeshObject target, MeshEvents type, MeshObject other)
        {
            if (target.IsObserved) _reports.Add((target, new MeshChange(type, other)));
        }
        private void NoteMerge(MeshObject kept, MeshObject removed)
        {
            Note(kept, MeshEvents.Merge, removed);
            Note(removed, MeshEvents.Merge, kept);
        }

        private void TellReports()
        {
            if (_reports.Count == 0) return;
            var reports = _reports.ToArray();
            _reports.Clear();

            Tell(() =>
            {
                foreach (var (target, change) in reports) target.Report(change);
            });
        }

        private void ReportShape()
        {
            _observed.RemoveAll(part => part.IsDisposed);
            var changed = _observed.Where(part => part.HasChanged).ToArray();
            var removed = _removed.ToArray();

            foreach (var part in changed) part.Remember();
            foreach (var part in _marked) part.IsMarked = false;
            _marked.Clear();
            _removed.Clear();
            _hasChanged = false;

            Tell(() =>
            {
                foreach (var part in removed) part.ReleaseListeners();
                foreach (var part in changed) part.Report(new MeshChange(MeshEvents.Shape));
                Report(new MeshChange(MeshEvents.Shape));
            });
        }

        // Listeners follow this Element, so it has to stay as it is until all of them have heard of the change.
        private void Tell(Action report)
        {
            _isReporting = true;
            try { report(); }
            finally { _isReporting = false; }
        }

        // Output
        /// <summary>
        /// Adds this Element to a buffer.
        /// </summary>
        public void WriteTo(MeshBuffer buffer) => MeshWriter.Write(new[] { this }, buffer);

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

                foreach (var poly in _polys)
                {
                    poly.IsDisposed = true;
                    foreach (var part in poly.Parts) part.IsDisposed = true;
                }

                Model.Remove(this);
                foreach (var part in _observed.ToArray()) part.ReleaseListeners();
                ReleaseListeners();
            }
            finally
            {
                Model.EndEdit();
            }
        }
    }
}
