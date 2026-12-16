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
        // Content --------------------
        // Vertex
        internal Vertex SplitVertex(Vertex vertex, Face[] faces)
        {
            vertex.ThrowIfDisposed();
            if (faces == null) throw new ArgumentNullException(nameof(faces));

            using (Edit())
            {
                ValidatePart(vertex, nameof(vertex));
                var taken = new HashSet<Face>(faces);
                var all = vertex.Faces;
                if (taken.Count == 0 || !taken.All(all.Contains))
                    throw new ArgumentException("Every Face must use the Vertex.", nameof(faces));
                if (taken.Count == all.Count)
                    throw new ArgumentException("One Face has to stay on the Vertex.", nameof(faces));

                var added = Separate(vertex, taken, out var copies);
                CopySegments(copies);
                FinishStep();

                return added;
            }
        }

        // Gives the Faces a Vertex of their own. An Edge between them and the rest is left to the rest.
        private Vertex Separate(Vertex vertex, HashSet<Face> faces, out List<(Edge Edge, Edge Copy)> copies)
        {
            var added = Add(vertex.Poly, new Vertex(vertex.Position));
            copies = new List<(Edge, Edge)>();
            foreach (var face in vertex.Faces.Where(faces.Contains)) MoveCorner(face, vertex, added);

            foreach (var edge in vertex.EdgeList.ToArray())
            {
                var users = edge.Faces;
                var taken = users.Where(faces.Contains).ToArray();
                if (edge.Segment != null) _broken.Add(edge.Segment);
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
                Note(edge, MeshEvents.Replace, copy);
            }

            _loose.Add(vertex.Poly);
            Note(vertex, MeshEvents.Split, added);

            return added;
        }

        // Both sides of the gap get a line when there was one.
        private void CopySegments(List<(Edge Edge, Edge Copy)> copies)
        {
            var copyOf = copies.ToDictionary(pair => pair.Edge, pair => pair.Copy);
            var segments = copyOf.Keys.Select(edge => edge.Segment).Where(segment => segment != null).Distinct();

            foreach (var segment in segments.ToArray())
            {
                var links = segment.Links.Where(link => copyOf.ContainsKey(link.Edge))
                    .Select(link => new Segment.Link(copyOf[link.Edge], link.IsForward));
                foreach (var run in GetRuns(links)) Note(segment, MeshEvents.Replace, AddSegment(run));
            }
        }

        internal void MergeVertices(Vertex vertex, Vertex other)
        {
            vertex.ThrowIfDisposed();

            using (Edit())
            {
                ValidatePart(vertex, nameof(vertex));
                ValidatePart(other, nameof(other));
                if (vertex == other)
                    throw new ArgumentException("A Vertex cannot be merged with itself.", nameof(other));
                ValidateFaces(new Dictionary<Vertex, Vertex> { [other] = vertex }, Array.Empty<Face>());

                Join(vertex.Poly, other.Poly);
                Absorb(vertex, other);
                FinishStep();
            }
        }

        private void Absorb(Vertex vertex, Vertex other)
        {
            foreach (var face in other.Faces) MoveCorner(face, other, vertex);

            if (vertex.TryGetEdge(other, out var between))
            {
                RemoveEdge(between);
                _bare.Add(vertex);
            }

            foreach (var edge in other.EdgeList.ToArray())
            {
                var isDouble = vertex.TryGetEdge(edge.GetOther(other), out var kept);
                MoveEnd(edge, other, vertex);
                if (isDouble) Unite(kept, edge, true);
            }

            Discard(other);
            NoteMerge(vertex, other);
        }

        // Edge
        internal Edge SplitEdge(Edge edge, float rate)
        {
            edge.ThrowIfDisposed();
            if (!(rate > 0f && rate < 1f)) throw new ArgumentOutOfRangeException(nameof(rate));

            using (Edit())
            {
                ValidatePart(edge, nameof(edge));
                var (from, to) = (edge.From, edge.To);
                var faces = edge.Faces;
                if (faces.Select(GetApex).Distinct().Count() < faces.Count)
                    throw new InvalidOperationException("Both Faces of the Edge use the same three Vertices.");

                var middle = Add(edge.Poly, new Vertex(Vector3.Lerp(from.Position, to.Position, rate)));
                MoveEnd(edge, to, middle);
                var added = AddEdge(middle, to, edge.IsSmooth);
                if (edge.Segment != null) AddLink(edge.Segment);
                foreach (var face in faces) Cut(face);
                if (added.IsUnused) _unused.Add(added);

                Note(edge, MeshEvents.Split, added);
                FinishStep();

                return added;

                Vertex GetApex(Face face) => face.VertexArray.First(vertex => vertex != from && vertex != to);

                void AddLink(Segment segment) => SetLinks(segment, segment.Links.SelectMany(link =>
                    link.Edge != edge ? new[] { link }
                    : link.IsForward ? new[] { link, new Segment.Link(added, true) }
                    : new[] { new Segment.Link(added, false), link }).ToArray());

                // The Face keeps the side of the Edge it already knows.
                void Cut(Face face)
                {
                    var apex = GetApex(face);
                    var uv = Vector2.Lerp(GetUV(from), GetUV(to), rate);
                    AddEdge(middle, apex, true);
                    var other = Add(face.Poly, new Face(face.VertexArray, face.Material));
                    var (vertices, uvs) = (face.VertexArray, face.UVArray);

                    Connect(other, Replace(vertices, from, middle), ExchangeUV(from));
                    Connect(face, Replace(vertices, to, middle), ExchangeUV(to));
                    Note(face, MeshEvents.Split, other);

                    Vector2 GetUV(Vertex vertex) => face.UVArray[face.IndexOf(vertex)];
                    Vector2[] ExchangeUV(Vertex vertex) =>
                        uvs.Select((each, i) => vertices[i] == vertex ? uv : each).ToArray();
                }
            }
        }

        internal void MergeEdges(Edge edge, Edge other)
        {
            edge.ThrowIfDisposed();

            using (Edit())
            {
                ValidatePart(edge, nameof(edge));
                ValidatePart(other, nameof(other));
                if (edge == other) throw new ArgumentException("An Edge cannot be merged with itself.", nameof(other));

                var middle = other.From == edge.From || other.From == edge.To ? other.From : other.To;
                if (middle != edge.From && middle != edge.To)
                    throw new ArgumentException("The Edges must share a Vertex.", nameof(other));

                // The Faces on the other Edge lose their area. An Edge that already reaches over to the far end is
                // replaced by this one, and brings its own Faces along.
                var (start, end) = (edge.GetOther(middle), other.GetOther(middle));
                var gone = other.Faces;
                var beside = start.TryGetEdge(end, out var across) ? edge.Faces.Concat(across.Faces) : edge.Faces;
                if (!edge.IsUnused && beside.All(gone.Contains))
                    throw new InvalidOperationException("No Face would be left beside the Edge.");
                ValidateFaces(new Dictionary<Vertex, Vertex> { [middle] = end }, gone);

                foreach (var face in gone)
                {
                    var side = face.GetOtherEdge(middle, other);
                    if (side == edge) continue;

                    if (side.GetOther(face) is { } next && !gone.Contains(next)) NoteMerge(next, face);
                    CarryUV(face, side);
                }

                foreach (var face in gone) RemoveFace(face);
                RemoveEdge(other);
                foreach (var face in middle.Faces) MoveCorner(face, middle, end);

                foreach (var each in middle.EdgeList.ToArray())
                {
                    var isDouble = end.TryGetEdge(each.GetOther(middle), out var kept);
                    MoveEnd(each, middle, end);
                    if (isDouble && each == edge) Unite(edge, kept, true);
                    else if (isDouble) Unite(kept, each, false);
                }

                Discard(middle);
                NoteMerge(edge, other);
                FinishStep();

                // The Faces around the Vertex follow it to the end, where the removed Face knows the right UV.
                void CarryUV(Face face, Edge side)
                {
                    var (before, after) = (GetUV(face, middle), GetUV(face, end));

                    while (side != edge && side != other)
                    {
                        face = side.GetOther(face);
                        if (face == null || gone.Contains(face) || GetUV(face, middle) != before) return;

                        var corner = face.IndexOf(middle);
                        face.UVArray = face.UVArray.Select((uv, i) => i == corner ? after : uv).ToArray();
                        side = face.GetOtherEdge(middle, side);
                    }
                }

                static Vector2 GetUV(Face face, Vertex vertex) => face.UVArray[face.IndexOf(vertex)];
            }
        }

        // Segment
        internal Segment SplitSegment(Segment segment, Vertex vertex)
        {
            segment.ThrowIfDisposed();

            using (Edit())
            {
                ValidatePart(segment, nameof(segment));
                ValidatePart(vertex, nameof(vertex));
                var links = segment.Links;
                var count = Array.FindIndex(links, link => link.End == vertex) + 1;
                if (count == 0 || count == links.Length)
                    throw new ArgumentException("The Vertex must be between the ends.", nameof(vertex));

                var added = AddSegment(links.Skip(count).ToArray());
                SetLinks(segment, links.Take(count).ToArray());
                Note(segment, MeshEvents.Split, added);
                FinishStep();

                return added;
            }
        }

        internal void MergeSegments(Segment segment, Segment other)
        {
            segment.ThrowIfDisposed();

            using (Edit())
            {
                ValidatePart(segment, nameof(segment));
                ValidatePart(other, nameof(other));
                if (segment == other)
                    throw new ArgumentException("A Segment cannot be merged with itself.", nameof(other));

                var (own, added) = (segment.Links, other.Links);
                var turned = added.Reverse().Select(link => new Segment.Link(link.Edge, !link.IsForward));
                var links = segment.To == other.From ? own.Concat(added)
                    : segment.To == other.To ? own.Concat(turned)
                    : segment.From == other.To ? added.Concat(own)
                    : segment.From == other.From ? turned.Concat(own)
                    : throw new ArgumentException("The Segments must have an end in common.", nameof(other));

                SetLinks(segment, links.ToArray());
                Discard(other);
                NoteMerge(segment, other);
                FinishStep();
            }
        }

        // Poly
        internal Poly SplitPoly(Poly poly, Face[] faces)
        {
            poly.ThrowIfDisposed();
            if (faces == null) throw new ArgumentNullException(nameof(faces));

            using (Edit())
            {
                Settle();
                ValidatePart(poly, nameof(poly));
                foreach (var face in faces) ValidatePart(face, nameof(faces));
                var taken = new HashSet<Face>(faces);
                if (taken.Count == 0 || taken.Count == poly.Faces.Count || taken.Any(face => face.Poly != poly))
                    throw new ArgumentException("Some Faces of the Poly have to come off and some have to stay.",
                        nameof(faces));
                if (!IsAttached())
                    throw new ArgumentException("The Faces have to be attached to each other.", nameof(faces));

                var copies = new List<(Edge, Edge)>();
                var seam = taken.SelectMany(face => face.VertexArray).Distinct()
                    .Where(vertex => !vertex.Faces.All(taken.Contains)).ToArray();

                foreach (var vertex in seam)
                {
                    Separate(vertex, taken, out var added);
                    copies.AddRange(added);
                }

                CopySegments(copies);
                RepairSegments();
                var result = MoveToNewPoly(GetAttached(faces[0].VertexArray[0]));
                Mark(poly);
                Settle();

                return result;

                bool IsAttached()
                {
                    var rest = new HashSet<Face>(taken);
                    var next = new Stack<Face>();
                    next.Push(faces[0]);
                    rest.Remove(faces[0]);

                    while (next.Count > 0)
                    {
                        foreach (var face in next.Pop().VertexArray.SelectMany(vertex => vertex.Faces))
                            if (rest.Remove(face)) next.Push(face);
                    }

                    return rest.Count == 0;
                }
            }
        }

        internal void MergePolys(Poly poly, Poly other, float distance)
        {
            poly.ThrowIfDisposed();
            if (!(distance >= 0f)) throw new ArgumentOutOfRangeException(nameof(distance));

            using (Edit())
            {
                Settle();
                ValidatePart(poly, nameof(poly));
                ValidatePart(other, nameof(other));
                if (poly == other) throw new ArgumentException("A Poly cannot be merged with itself.", nameof(other));

                var pairs = new Dictionary<Vertex, Vertex>();

                foreach (var vertex in other.Vertices)
                {
                    var nearest = poly.Vertices.OrderBy(GetDistance).First();
                    if (GetDistance(nearest) <= distance) pairs.Add(vertex, nearest);

                    float GetDistance(Vertex each) => Vector3.Distance(each.Position, vertex.Position);
                }

                if (pairs.Count == 0)
                    throw new InvalidOperationException("The Polys have no Vertices at the same place.");
                ValidateFaces(pairs, Array.Empty<Face>());

                Join(poly, other);
                foreach (var (removed, kept) in pairs) Absorb(kept, removed);
                Settle();
            }
        }

        // Element
        /// <summary>
        /// Moves the given Polys to a new Element.
        /// </summary>
        public Element Split(params Poly[] polys)
        {
            if (polys == null) throw new ArgumentNullException(nameof(polys));

            using (Edit())
            {
                Settle();
                foreach (var poly in polys) ValidatePart(poly, nameof(polys));
                var taken = polys.Distinct().ToArray();
                if (taken.Length == 0 || taken.Length == _polys.Count)
                    throw new ArgumentException("Some Polys have to move and some have to stay.", nameof(polys));

                var added = Model.CreateElement();

                using (added.Edit())
                {
                    added.Receive(this, taken);
                    Tell(() => Report(new MeshChange(MeshEvents.Split, added)));
                }

                return added;
            }
        }

        /// <summary>
        /// Takes over every Poly of another Element. They stay apart until they are merged themselves.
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
                Receive(other, other._polys.ToArray());

                Tell(() =>
                {
                    Report(new MeshChange(MeshEvents.Merge, other));
                    other.Report(new MeshChange(MeshEvents.Merge, this));
                });

                other.Dispose();
            }
        }

        private void Receive(Element source, Poly[] polys)
        {
            foreach (var poly in polys)
            {
                source._polys.TakePart(poly);
                poly.Owner = this;
                _polys.AddPart(poly);
            }

            Give(source._observed, _observed);
            Give(source._marked, _marked);
            (_hasChanged, source._hasChanged) = (true, true);

            void Give(List<MeshPart> from, List<MeshPart> to)
            {
                to.AddRange(from.Where(part => part.Element == this));
                from.RemoveAll(part => part.Element == this);
            }
        }
    }
}
