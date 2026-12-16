using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // Split and Merge. A Split keeps the object it is called on and returns the new one; a Merge keeps the object it is
    // called on and disposes the other. Everything else stays the same object, so whatever is attached stays attached.
    // An edit that is not possible throws before it changes anything.
    public partial class Element
    {
        // Vertex
        internal Vertex SplitVertex(Vertex vertex, Poly[] polys)
        {
            vertex.ThrowIfDisposed();
            if (polys == null) throw new ArgumentNullException(nameof(polys));

            using (Edit())
            {
                RemoveUnused();
                ValidatePart(vertex, nameof(vertex));
                var taken = new HashSet<Poly>(polys);
                var all = vertex.Polys;
                if (taken.Count == 0 || !taken.All(all.Contains))
                    throw new ArgumentException("Every Poly must use the Vertex.", nameof(polys));
                if (taken.Count == all.Count)
                    throw new ArgumentException("One Poly has to stay on the Vertex.", nameof(polys));

                var copies = new List<(Edge Edge, Edge Copy)>();
                var added = Separate(vertex, taken, copies);
                Tell(() =>
                {
                    vertex.Report(MeshEvents.Split, added);
                    foreach (var (edge, copy) in copies) edge.Report(MeshEvents.Replace, copy);
                });

                return added;
            }
        }

        // Gives the Polys a Vertex of their own. An Edge between them and the rest is left to the rest.
        private Vertex Separate(Vertex vertex, HashSet<Poly> polys, List<(Edge, Edge)> copies)
        {
            var added = Add(_vertices, new Vertex(this, vertex.Position));

            foreach (var poly in vertex.Polys.Where(polys.Contains))
            {
                poly.VertexArray = Replace(poly.VertexArray, vertex, added);
                Mark(poly);
            }

            foreach (var edge in vertex.EdgeList.ToArray())
            {
                var users = edge.Polys;
                var taken = users.Where(polys.Contains).ToArray();
                if (taken.Length == 0) continue;

                if (taken.Length == users.Count)
                {
                    MoveEnd(edge, vertex, added);
                    continue;
                }

                var isForward = edge.Forward == taken[0];
                var copy = edge.From == vertex
                    ? AddEdge(added, edge.To, edge.IsSmooth)
                    : AddEdge(edge.From, added, edge.IsSmooth);

                if (isForward) (copy.Forward, edge.Forward) = (taken[0], null);
                else (copy.Backward, edge.Backward) = (taken[0], null);
                taken[0].EdgeArray = Replace(taken[0].EdgeArray, edge, copy);
                copies.Add((edge, copy));
            }

            return added;
        }

        internal void MergeVertices(Vertex vertex, Vertex other)
        {
            vertex.ThrowIfDisposed();

            using (Edit())
            {
                RemoveUnused();
                ValidatePart(vertex, nameof(vertex));
                ValidatePart(other, nameof(other));
                if (vertex == other)
                    throw new ArgumentException("A Vertex cannot be merged with itself.", nameof(other));
                if (other.Polys.Any(poly => poly.IndexOf(vertex) >= 0))
                    throw new InvalidOperationException("A Poly uses both Vertices.");

                // Edges that end at the same third Vertex come to lie on each other and have to become one.
                var pairs = new List<(Edge Kept, Edge Removed)>();

                foreach (var edge in other.EdgeList)
                {
                    if (!vertex.TryGetEdge(edge.GetOther(other), out var kept)) continue;
                    var isSameWay = (edge.From == other) == (kept.From == vertex);
                    var (forward, backward) = isSameWay
                        ? (edge.Forward, edge.Backward)
                        : (edge.Backward, edge.Forward);
                    if ((forward != null && kept.Forward != null) || (backward != null && kept.Backward != null))
                        throw TooManyPolys();

                    pairs.Add((kept, edge));
                }

                foreach (var poly in other.Polys)
                {
                    poly.VertexArray = Replace(poly.VertexArray, other, vertex);
                    Mark(poly);
                }

                foreach (var (kept, removed) in pairs)
                {
                    foreach (var poly in removed.Polys)
                    {
                        poly.EdgeArray = Replace(poly.EdgeArray, removed, kept);
                        SetSide(kept, poly.VertexArray[Array.IndexOf(poly.EdgeArray, kept)], poly);
                    }

                    removed.GetOther(other).EdgeList.Remove(removed);
                    other.EdgeList.Remove(removed);
                    Discard(_edges, removed);
                }

                foreach (var edge in other.EdgeList.ToArray()) MoveEnd(edge, other, vertex);
                Discard(_vertices, other);

                Tell(() =>
                {
                    ReportMerge(vertex, other);
                    foreach (var (kept, removed) in pairs) removed.Report(MeshEvents.Replace, kept);
                });
            }
        }

        // Edge
        internal Edge SplitEdge(Edge edge, float rate)
        {
            edge.ThrowIfDisposed();
            if (!(rate > 0f && rate < 1f)) throw new ArgumentOutOfRangeException(nameof(rate));

            using (Edit())
            {
                RemoveUnused();
                ValidatePart(edge, nameof(edge));
                var (from, to) = (edge.From, edge.To);
                var middle = Add(_vertices, new Vertex(this, Vector3.Lerp(from.Position, to.Position, rate)));

                edge.To = middle;
                to.EdgeList.Remove(edge);
                middle.EdgeList.Add(edge);
                var added = AddEdge(middle, to, edge.IsSmooth);
                (added.Forward, added.Backward) = (edge.Forward, edge.Backward);
                Mark(edge);

                foreach (var poly in edge.Polys)
                {
                    var index = Array.IndexOf(poly.EdgeArray, edge);
                    var isForward = poly.VertexArray[index] == from;
                    var (first, second) = isForward ? (edge, added) : (added, edge);
                    var (start, end) = (poly.UVArray[index], poly.UVArray[(index + 1) % poly.UVArray.Length]);

                    poly.VertexArray = Insert(poly.VertexArray, index + 1, middle);
                    poly.UVArray = Insert(
                        poly.UVArray, index + 1, Vector2.Lerp(start, end, isForward ? rate : 1f - rate));
                    poly.EdgeArray = Insert(Replace(poly.EdgeArray, edge, first), index + 1, second);
                    Mark(poly);
                }

                Tell(() => edge.Report(MeshEvents.Split, added));

                return added;
            }
        }

        internal void MergeEdges(Edge edge, Edge other)
        {
            edge.ThrowIfDisposed();

            using (Edit())
            {
                RemoveUnused();
                ValidatePart(edge, nameof(edge));
                ValidatePart(other, nameof(other));
                if (edge == other) throw new ArgumentException("An Edge cannot be merged with itself.", nameof(other));

                var middle = other.From == edge.From || other.From == edge.To ? other.From : other.To;
                if (middle != edge.From && middle != edge.To)
                    throw new ArgumentException("The Edges must share a Vertex.", nameof(other));
                if (middle.EdgeList.Count != 2)
                    throw new InvalidOperationException("Another Edge uses the Vertex between the Edges.");

                var polys = edge.Polys;
                var end = other.GetOther(middle);
                if (polys.Any(poly => poly.VertexArray.Length == 3))
                    throw new InvalidOperationException("A Poly needs three Vertices.");
                if (edge.GetOther(middle).TryGetEdge(end, out _))
                    throw new InvalidOperationException("Another Edge already joins these Vertices.");

                foreach (var poly in polys)
                {
                    poly.UVArray = RemoveAt(poly.UVArray, poly.IndexOf(middle));
                    poly.VertexArray = RemoveAt(poly.VertexArray, poly.IndexOf(middle));
                    poly.EdgeArray = RemoveAt(poly.EdgeArray, Array.IndexOf(poly.EdgeArray, other));
                    Mark(poly);
                }

                MoveEnd(edge, middle, end);
                end.EdgeList.Remove(other);
                Discard(_edges, other);
                Discard(_vertices, middle);

                // The outline of a Poly can start at either of its ends, so the Edges may be one place off.
                foreach (var poly in polys) Align(poly);
                Tell(() => ReportMerge(edge, other));
            }
        }

        // Poly
        internal Poly SplitPoly(Poly poly, Vertex first, Vertex second)
        {
            poly.ThrowIfDisposed();

            using (Edit())
            {
                RemoveUnused();
                ValidatePart(poly, nameof(poly));
                ValidatePart(first, nameof(first));
                ValidatePart(second, nameof(second));

                var (start, end, count) = (poly.IndexOf(first), poly.IndexOf(second), poly.VertexArray.Length);
                if (start < 0 || end < 0) throw new ArgumentException("The Poly must use both Vertices.");
                var length = (end - start + count) % count;
                if (length < 2 || length > count - 2)
                    throw new ArgumentException("A Poly is cut between two Vertices that are not neighbors.");
                if (first.TryGetEdge(second, out _))
                    throw new InvalidOperationException("Another Edge already joins these Vertices.");

                var (kept, rest) = (Run(start, length + 1), Run(end, count - length + 1));
                var added = Add(_polys, new Poly(this, poly.Material));
                Disconnect(poly);
                Connect(poly, kept.Vertices, kept.UVs);
                Connect(added, rest.Vertices, rest.UVs);
                Tell(() => poly.Report(MeshEvents.Split, added));

                return added;

                (Vertex[] Vertices, Vector2[] UVs) Run(int from, int size) => (
                    Enumerable.Range(from, size).Select(i => poly.VertexArray[i % count]).ToArray(),
                    Enumerable.Range(from, size).Select(i => poly.UVArray[i % count]).ToArray());
            }
        }

        internal void MergePolys(Poly poly, Poly other)
        {
            poly.ThrowIfDisposed();

            using (Edit())
            {
                RemoveUnused();
                ValidatePart(poly, nameof(poly));
                ValidatePart(other, nameof(other));
                if (poly == other) throw new ArgumentException("A Poly cannot be merged with itself.", nameof(other));

                var edges = poly.EdgeArray;
                var count = edges.Length;
                var shared = edges.Count(edge => edge.GetOther(poly) == other);
                if (shared == 0) throw new ArgumentException("The Polys must share an Edge.", nameof(other));

                // The shared Edges have to follow each other, or the outline would fall apart.
                var start = Enumerable.Range(0, count).FirstOrDefault(i => IsShared(i) && !IsShared(i + count - 1));
                var isRun = Enumerable.Range(start, shared).All(IsShared);

                var (from, to) = (At(poly, start), At(poly, start + shared));
                var own = Enumerable.Range(start + shared, count - shared + 1).Select(i => Corner(poly, i));
                var otherCount = other.VertexArray.Length;
                var added = Enumerable.Range(other.IndexOf(from) + 1, Math.Max(otherCount - shared - 1, 0))
                    .Select(i => Corner(other, i));
                var outline = own.Concat(added).ToArray();

                if (!isRun || outline.Length < 3
                    || outline.Select(corner => corner.Vertex).Distinct().Count() != outline.Length)
                {
                    throw new InvalidOperationException("The Polys do not make one outline without a hole.");
                }

                Disconnect(poly);
                Disconnect(other);
                Discard(_polys, other);
                Connect(
                    poly,
                    outline.Select(corner => corner.Vertex).ToArray(),
                    outline.Select(corner => corner.UV).ToArray());
                RemoveUnused();
                Tell(() => ReportMerge(poly, other));

                bool IsShared(int i) => edges[i % count].GetOther(poly) == other;
                static Vertex At(Poly poly, int i) => poly.VertexArray[i % poly.VertexArray.Length];
                static (Vertex Vertex, Vector2 UV) Corner(Poly poly, int i) =>
                    (At(poly, i), poly.UVArray[i % poly.UVArray.Length]);
            }
        }

        // Element
        /// <summary>
        /// Moves the given Polys to a new Element. Only Vertices and Edges that the rest still uses are copied.
        /// </summary>
        public Element Split(params Poly[] polys)
        {
            if (polys == null) throw new ArgumentNullException(nameof(polys));

            using (Edit())
            {
                RemoveUnused();
                foreach (var poly in polys) ValidatePart(poly, nameof(polys));
                var taken = new HashSet<Poly>(polys);
                if (taken.Count == 0 || taken.Count == _polys.Count)
                    throw new ArgumentException("Some Polys have to move and some have to stay.", nameof(polys));

                var seam = taken.SelectMany(poly => poly.VertexArray).Distinct()
                    .Where(vertex => !vertex.Polys.All(taken.Contains)).ToArray();
                var edges = new List<(Edge Edge, Edge Copy)>();
                var vertices = seam.Select(vertex => (Vertex: vertex, Copy: Separate(vertex, taken, edges))).ToArray();
                var added = Model.CreateElement();

                using (added.Edit())
                {
                    added.Receive(this, taken);

                    // Listeners of the moved parts are told from here, so both Elements have to stay as they are.
                    Tell(() => added.Tell(() =>
                    {
                        foreach (var (vertex, copy) in vertices) vertex.Report(MeshEvents.Split, copy);
                        foreach (var (edge, copy) in edges) edge.Report(MeshEvents.Replace, copy);
                        Report(MeshEvents.Split, added);
                    }));
                }

                return added;
            }
        }

        /// <summary>
        /// Takes over every part of another Element. Vertices at the same position stay apart until they are merged.
        /// </summary>
        public void Merge(Element other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            other.ThrowIfDisposed();
            if (other == this) throw new ArgumentException("An Element cannot be merged with itself.", nameof(other));
            if (other.Model != Model) throw new ArgumentException("The Elements must share a Model.", nameof(other));
            if (other._depth > 0 || other._isReporting)
                throw new InvalidOperationException("The other Element is being edited.");

            using (Edit())
            {
                Receive(other, other._polys);
                foreach (var vertex in other._vertices.ToArray()) Receive(other, other._vertices, _vertices, vertex);

                Tell(() => ReportMerge(this, other));
                other.Dispose();
            }
        }

        private void Receive(Element source, IEnumerable<Poly> polys)
        {
            var moved = polys.ToArray();
            foreach (var edge in moved.SelectMany(poly => poly.EdgeArray).Distinct().ToArray())
                Receive(source, source._edges, _edges, edge);
            foreach (var vertex in moved.SelectMany(poly => poly.VertexArray).Distinct().ToArray())
                Receive(source, source._vertices, _vertices, vertex);
            foreach (var poly in moved) Receive(source, source._polys, _polys, poly);
        }

        private void Receive<T>(Element source, List<T> from, List<T> to, T part) where T : MeshPart
        {
            source.Take(from, part);
            part.Element = this;
            Add(to, part);
            if (part.IsObserved) Observe(part);
            if (part.IsMarked) _marked.Add(part);
        }

        // Internal
        private static void ReportMerge(MeshObject kept, MeshObject removed)
        {
            kept.Report(MeshEvents.Merge, removed);
            removed.Report(MeshEvents.Merge, kept);
        }

        private void MoveEnd(Edge edge, Vertex from, Vertex to)
        {
            if (edge.From == from) edge.From = to;
            else edge.To = to;
            from.EdgeList.Remove(edge);
            to.EdgeList.Add(edge);
            Mark(edge);
        }

        private static void Align(Poly poly)
        {
            var (from, to) = (poly.VertexArray[0], poly.VertexArray[1]);
            var first = Array.FindIndex(poly.EdgeArray, edge =>
                (edge.From == from && edge.To == to) || (edge.From == to && edge.To == from));
            if (first > 0) poly.EdgeArray = poly.EdgeArray.Skip(first).Concat(poly.EdgeArray.Take(first)).ToArray();
        }

        private static T[] Replace<T>(T[] source, T from, T to) where T : class =>
            source.Select(item => item == from ? to : item).ToArray();

        private static T[] Insert<T>(T[] source, int index, T item)
        {
            var result = new T[source.Length + 1];
            Array.Copy(source, result, index);
            result[index] = item;
            Array.Copy(source, index, result, index + 1, source.Length - index);

            return result;
        }

        private static T[] RemoveAt<T>(T[] source, int index) => source.Where((_, i) => i != index).ToArray();
    }
}
