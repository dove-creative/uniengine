using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    // The steps every edit is made of. They do not check whether the edit is possible.
    public partial class Element
    {
        // Internal
        // What the running edit may have left without a Face, with a gap, or in pieces.
        private readonly HashSet<Edge> _unused = new();
        private readonly HashSet<Vertex> _bare = new();
        private readonly HashSet<Segment> _broken = new();
        private readonly HashSet<Poly> _loose = new();


        // Content --------------------
        // Adding
        private Poly AddPoly()
        {
            var poly = new Poly(this);
            _polys.AddPart(poly);
            _hasChanged = true;

            return poly;
        }

        private T Add<T>(Poly poly, T part) where T : PolyPart
        {
            poly.Add(part);
            _hasChanged = true;
            Follow(part);

            return part;
        }

        private Edge AddEdge(Vertex from, Vertex to, bool isSmooth)
        {
            var edge = Add(from.Poly, new Edge(from, to, isSmooth));
            from.EdgeList.Add(edge);
            to.EdgeList.Add(edge);

            return edge;
        }

        private Segment AddSegment(Segment.Link[] links)
        {
            var segment = Add(links[0].Edge.Poly, new Segment());
            SetLinks(segment, links);

            return segment;
        }

        private Face AddFace(Vertex[] vertices, int material, Vector2[] uvs = null)
        {
            var face = Add(vertices[0].Poly, new Face(vertices, material));
            Connect(face, vertices, uvs ?? new Vector2[3]);

            return face;
        }

        private void Connect(Face face, Vertex[] vertices, Vector2[] uvs)
        {
            var edges = new Edge[3];

            for (int i = 0; i < 3; i++)
            {
                edges[i] = GetEdge(vertices[i], vertices[(i + 1) % 3]);
                edges[i].SetSide(vertices[i], face);
            }

            (face.VertexArray, face.EdgeArray, face.UVArray) = (vertices, edges, uvs);
            Mark(face);
        }

        private Edge GetEdge(Vertex from, Vertex to) =>
            from.TryGetEdge(to, out var edge) ? edge : AddEdge(from, to, false);

        private void SetLinks(Segment segment, Segment.Link[] links)
        {
            segment.Links = links;
            foreach (var link in links) link.Edge.Segment = segment;
            Mark(segment);
        }

        // Removing
        internal void Remove(MeshPart part)
        {
            using (Edit())
            {
                if (part is Segment segment)
                {
                    foreach (var link in segment.Links) link.Edge.Segment = null;
                    Discard(segment);
                    return;
                }

                var faces = part switch
                {
                    Vertex vertex => vertex.Faces,
                    Edge edge => edge.Faces,
                    Poly poly => poly.Faces.ToArray(),
                    _ => new[] { (Face)part },
                };

                foreach (var face in faces) RemoveFace(face);

                // A Vertex that no Face has used yet has nothing else to take it away.
                if ((part as Vertex ?? (part as Poly)?.Vertices[0]) is { EdgeList: { Count: 0 } } unused)
                {
                    _loose.Add(unused.Poly);
                    Discard(unused);
                }
            }
        }

        // Its Edges stay until the edit ends, so that the same edit can put another Face on them.
        private void RemoveFace(Face face)
        {
            for (int i = 0; i < 3; i++)
            {
                face.EdgeArray[i].SetSide(face.VertexArray[i], null);
                _unused.Add(face.EdgeArray[i]);
            }

            _loose.Add(face.Poly);
            Discard(face);
        }

        private void RemoveEdge(Edge edge)
        {
            if (edge.Segment != null) _broken.Add(edge.Segment);
            edge.From.EdgeList.Remove(edge);
            edge.To.EdgeList.Remove(edge);
            Discard(edge);
        }

        private void Discard(MeshPart part)
        {
            if (part is Poly poly) _polys.TakePart(poly);
            else ((PolyPart)part).Poly.Take((PolyPart)part);

            part.IsDisposed = true;
            if (part.IsObserved) _removed.Add(part);
            Mark(part);
        }

        // Moving
        private void MoveEnd(Edge edge, Vertex from, Vertex to)
        {
            if (edge.From == from) edge.From = to;
            else edge.To = to;
            from.EdgeList.Remove(edge);
            to.EdgeList.Add(edge);
            Mark(edge);
        }

        private void MoveCorner(Face face, Vertex from, Vertex to)
        {
            face.VertexArray = Replace(face.VertexArray, from, to);
            Mark(face);
        }

        // Makes one Edge out of two that join the same Vertices. The removed one is replaced when both were at
        // the same place, and is simply gone otherwise.
        private void Unite(Edge kept, Edge removed, bool isReplaced)
        {
            var isSameWay = kept.From == removed.From;

            foreach (var face in removed.Faces)
            {
                if ((removed.Forward == face) == isSameWay) kept.Forward = face;
                else kept.Backward = face;
                face.EdgeArray = Replace(face.EdgeArray, removed, kept);
            }

            (removed.Forward, removed.Backward) = (null, null);

            if (isReplaced)
            {
                Note(removed, MeshEvents.Replace, kept);
                if (kept.Segment == null && removed.Segment != null) TakeLink();
                else if (removed.Segment != null && removed.Segment != kept.Segment)
                    Note(removed.Segment, MeshEvents.Replace, kept.Segment);
            }

            RemoveEdge(removed);

            void TakeLink() => SetLinks(removed.Segment, removed.Segment.Links.Select(link =>
                link.Edge == removed ? new Segment.Link(kept, link.IsForward == isSameWay) : link).ToArray());
        }

        private void Join(Poly kept, Poly other)
        {
            if (kept == other) return;

            foreach (var part in other.Parts.ToArray())
            {
                other.Take(part);
                kept.Add(part);
            }

            if (_loose.Remove(other)) _loose.Add(kept);
            Discard(other);
            Mark(kept);
            NoteMerge(kept, other);
        }

        private Poly MoveToNewPoly(IReadOnlyCollection<Vertex> piece)
        {
            var source = piece.First().Poly;
            var edges = piece.SelectMany(vertex => vertex.EdgeList).Distinct().ToArray();
            var segments = edges.Select(edge => edge.Segment).Where(segment => segment != null).Distinct();
            var faces = edges.SelectMany(edge => edge.Faces).Distinct();
            var parts = piece.Concat<PolyPart>(edges).Concat(segments).Concat(faces).ToArray();
            var added = AddPoly();

            foreach (var part in parts)
            {
                source.Take(part);
                added.Add(part);
            }

            Mark(added);
            Note(source, MeshEvents.Split, added);

            return added;
        }

        // Cleanup
        // Within a larger edit, what has no Face can still get one, so it stays until that edit ends.
        private void FinishStep()
        {
            if (_depth == 1)
            {
                Settle();
                return;
            }

            RepairSegments();
            TellReports();
        }

        // Removes what no Face uses any more, gives everything that came apart its own object, and reports it.
        private void Settle()
        {
            foreach (var edge in _unused)
            {
                if (edge.IsDisposed || !edge.IsUnused) continue;

                RemoveEdge(edge);
                if (edge.From.EdgeList.Count == 0) Discard(edge.From);
                if (edge.To.EdgeList.Count == 0) Discard(edge.To);
            }

            foreach (var vertex in _bare)
                if (!vertex.IsDisposed && vertex.EdgeList.Count == 0) Discard(vertex);

            _unused.Clear();
            _bare.Clear();
            RepairSegments();

            foreach (var poly in _loose) Divide(poly);
            _loose.Clear();
            TellReports();
        }

        private void RepairSegments()
        {
            foreach (var segment in _broken.Where(segment => !segment.IsDisposed))
            {
                var runs = GetRuns(segment.Links.Where(link => !link.Edge.IsDisposed)).ToArray();

                if (runs.Length == 0)
                {
                    Discard(segment);
                    continue;
                }

                var kept = runs.OrderByDescending(run => run.Length).First();
                if (kept.Length == segment.Links.Length && kept[0].Edge == segment.Links[0].Edge) continue;

                SetLinks(segment, kept);
                foreach (var run in runs)
                    if (run != kept) Note(segment, MeshEvents.Split, AddSegment(run));
            }

            _broken.Clear();
        }

        // Splits a row of links wherever one does not go on from the one before.
        private static IEnumerable<Segment.Link[]> GetRuns(IEnumerable<Segment.Link> links)
        {
            var runs = new List<List<Segment.Link>>();

            foreach (var link in links)
            {
                if (runs.Count == 0 || runs[^1][^1].End != link.Start) runs.Add(new List<Segment.Link>());
                runs[^1].Add(link);
            }

            // A closed Segment goes on from its last link to its first.
            if (runs.Count > 1 && runs[^1][^1].End == runs[0][0].Start)
            {
                runs[0].InsertRange(0, runs[^1]);
                runs.RemoveAt(runs.Count - 1);
            }

            return runs.Select(run => run.ToArray());
        }

        private void Divide(Poly poly)
        {
            if (poly.IsDisposed) return;

            var rest = new HashSet<Vertex>(poly.Vertices);
            var pieces = new List<List<Vertex>>();

            foreach (var vertex in poly.Vertices)
            {
                if (!rest.Contains(vertex)) continue;
                var piece = GetAttached(vertex);
                rest.ExceptWith(piece);
                pieces.Add(piece);
            }

            if (pieces.Count == 0) Discard(poly);
            if (pieces.Count < 2) return;

            var kept = pieces.OrderByDescending(CountFaces).First();
            foreach (var piece in pieces)
                if (piece != kept) MoveToNewPoly(piece);
            Mark(poly);

            static int CountFaces(List<Vertex> piece) => piece.SelectMany(vertex => vertex.Faces).Distinct().Count();
        }

        private static List<Vertex> GetAttached(Vertex start)
        {
            var found = new HashSet<Vertex> { start };
            var result = new List<Vertex> { start };

            for (int i = 0; i < result.Count; i++)
            {
                foreach (var edge in result[i].EdgeList)
                {
                    var other = edge.GetOther(result[i]);
                    if (found.Add(other)) result.Add(other);
                }
            }

            return result;
        }

        private static T[] Replace<T>(T[] source, T from, T to) where T : class =>
            source.Select(item => item == from ? to : item).ToArray();

        // Validation
        private void ValidateOutline(IReadOnlyList<Vertex> vertices)
        {
            if (vertices == null) throw new ArgumentNullException(nameof(vertices));
            if (vertices.Count < 3) throw TooFewVertices(nameof(vertices));
            for (int i = 0; i < vertices.Count; i++) ValidatePart(vertices[i], nameof(vertices));
            // Most outlines are triangles.
            if (vertices.Count == 3
                ? vertices[0] == vertices[1] || vertices[1] == vertices[2] || vertices[2] == vertices[0]
                : vertices.Distinct().Count() != vertices.Count)
                throw new ArgumentException("An outline cannot use a Vertex twice.", nameof(vertices));

            for (int i = 0; i < vertices.Count; i++)
            {
                if (vertices[i].TryGetEdge(vertices[(i + 1) % vertices.Count], out var edge)
                    && edge.GetSide(vertices[i]) != null)
                {
                    throw TooManyFaces();
                }
            }
        }

        // Checks the Faces as they will be after their Vertices are exchanged and some of them are removed.
        private static void ValidateFaces(IReadOnlyDictionary<Vertex, Vertex> exchanges, IReadOnlyList<Face> removed)
        {
            if (FindFault(exchanges, removed) is { } fault) throw fault;
        }

        private static InvalidOperationException FindFault(
            IReadOnlyDictionary<Vertex, Vertex> exchanges, IReadOnlyList<Face> removed)
        {
            var faces = new HashSet<Face>(exchanges.Keys.SelectMany(vertex => vertex.Faces));
            faces.ExceptWith(removed);
            var sides = new HashSet<(Vertex, Vertex)>();

            foreach (var face in faces)
            {
                var vertices = face.VertexArray
                    .Select(vertex => exchanges.TryGetValue(vertex, out var other) ? other : vertex).ToArray();
                if (vertices.Distinct().Count() < 3) return new InvalidOperationException("A Face uses both Vertices.");

                for (int i = 0; i < 3; i++)
                {
                    var (from, to) = (vertices[i], vertices[(i + 1) % 3]);
                    if (!sides.Add((from, to))) return TooManyFaces();
                    if (from.TryGetEdge(to, out var edge) && edge.GetSide(from) is { } user
                        && !faces.Contains(user) && !removed.Contains(user))
                    {
                        return TooManyFaces();
                    }
                }
            }

            return null;
        }

        private void ValidatePart(MeshPart part, string name)
        {
            if (part == null) throw new ArgumentNullException(name);
            if (part.IsDisposed) throw new ObjectDisposedException(part.GetType().Name);
            if (part.Element != this) throw new ArgumentException("The part must belong to the same Element.", name);
        }

        private static ArgumentException TooFewVertices(string name) =>
            new("An outline needs three Vertices.", name);
        private static InvalidOperationException CannotFill() =>
            new("The outline crosses itself, has no area, or has no room for its inner Edges.");
        private static InvalidOperationException TooManyFaces() =>
            new("An Edge already has a Face on this side. Two Faces share an Edge in opposite directions.");
    }
}
