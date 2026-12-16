using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniEngine.Simplex;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.MeshFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("Mep")]
    public class MeshStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomMeshEdits(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[]
            {
                "CreateGrid", "CreatePoly", "AddFace", "Refill", "Move", "RemoveFace", "RemoveEdge", "RemoveVertex",
                "CreateSegment", "RemoveSegment", "SplitVertex", "MergeVertices", "SplitEdge", "MergeEdges",
                "SplitSegment", "MergeSegments", "SplitPoly", "MergePolys", "SplitElement", "MergeElements", "Restore",
                "Weld", "EditTogether",
            }, history => new Run().Verify(history)), seed);

        // The model knows only triangles and lines: lists of Vertices in order. Which Edges and Polys there are,
        // whether an edit is possible and what comes of it follows from them. Each directed side may exist only once.
        private class Run
        {
            private readonly Model _model = new();
            private readonly List<Mesh> _meshes = new();
            private readonly List<EdgePin> _pins = new();
            private Random _random;
            private string _context;
            // Edges that may have taken the place of another one between the same Vertices.
            private readonly HashSet<(Vertex, Vertex)> _exchanged = new();
            // Until the edit around several steps ends, Edges stay without a Face.
            private bool _isTogether;
            private bool _isLast;
            // Weld joins many Vertices in one call, so the states between them cannot be read from the result.
            private bool _isWelding;

            // These can be done between taking Faces away and filling the gap again, which is done more often.
            private static readonly string[] _steps =
            {
                "RemoveFace", "RemoveFace", "RemoveEdge", "RemoveVertex", "AddFace", "AddFace", "Refill", "Move",
                "CreateSegment", "SplitVertex", "MergeVertices", "SplitEdge", "MergeEdges", "MergeEdges",
                "SplitSegment", "MergeSegments", "Weld",
            };


            public void Verify(string[] history)
            {
                try
                {
                    Create();

                    for (int step = 0; step < history.Length; step++)
                    {
                        _context = $"step {step}, {history[step]}";
                        _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                        _exchanged.Clear();
                        _isLast = step == history.Length - 1;

                        // Earlier steps were verified when they were the last ones.
                        var (edges, polys) = _isLast ? (GetEdgesByEnds(), GetPolysByVertices()) : default;
                        Apply(Pick(_meshes), history[step]);
                        if (!_isLast) continue;

                        Compare(edges, polys, history[step] == "EditTogether");
                        CompareSearch();
                    }
                }
                finally
                {
                    _model.Dispose();
                    foreach (var pin in _pins) pin.Dispose();
                }
            }

            private void Create()
            {
                var mesh = new Mesh { Element = _model.CreateElement() };
                AddGrid(mesh, 2);
                foreach (var edge in GetEdges(mesh.Element)) _pins.Add(new EdgePin(edge, 0.3f));
                _meshes.Add(mesh);

                // From now on every edit has to keep what can be searched up to date.
                _model.FindVertices(Vector3.Zero, 0f);
                _model.FindEdges(Vector3.Zero, 0f);
                _model.FindFaces(Vector3.Zero, 0f);
            }

            // One line runs across the grid, and a closed one runs around it.
            private static void AddGrid(Mesh mesh, int columns)
            {
                var grid = CreateGrid(mesh.Element, columns, 2);
                var faces = grid.Cast<Vertex>().SelectMany(vertex => vertex.Faces).Distinct();
                mesh.Triangles.AddRange(faces.Select(face => new Triangle(face)));
                foreach (var vertex in grid) mesh.Positions.Add(vertex, vertex.Position);

                var row = Enumerable.Range(0, columns + 1).ToArray();
                AddLine(grid[1, 0], grid[1, 1], grid[1, 2]);
                AddLine(row.Select(x => grid[x, 0]).Append(grid[columns, 1])
                    .Concat(row.Reverse().Select(x => grid[x, 2]))
                    .Append(grid[0, 1]).Append(grid[0, 0]).ToArray());

                void AddLine(params Vertex[] vertices) =>
                    mesh.Lines.Add(new Line(mesh.Element.CreateSegment(vertices), vertices));
            }

            private void Apply(Mesh mesh, string action)
            {
                switch (action)
                {
                    case "CreateGrid": AddGrid(mesh, _random.Next(2, 6)); break;
                    case "CreatePoly": CreatePoly(mesh); break;
                    case "AddFace": AddFace(mesh); break;
                    case "Refill": Refill(mesh); break;
                    case "Move": Move(mesh); break;
                    case "RemoveFace":
                    {
                        var triangle = Pick(mesh.Triangles);
                        Remove(mesh, each => each == triangle, triangle.Face);
                        break;
                    }
                    case "RemoveEdge":
                    {
                        var (from, to) = Pick(mesh.Sides.ToList());
                        Remove(mesh, each => each.Has(from, to), GetEdge(from, to));
                        break;
                    }
                    case "RemoveVertex":
                    {
                        var vertex = PickVertex(mesh);
                        Remove(mesh, each => each.Has(vertex), vertex);
                        break;
                    }
                    case "CreateSegment": CreateSegment(mesh); break;
                    case "RemoveSegment":
                    {
                        if (mesh.Lines.Count == 0) break;
                        var line = Pick(mesh.Lines);
                        line.Segment.Dispose();
                        mesh.Lines.Remove(line);
                        break;
                    }
                    case "SplitVertex": SplitVertex(mesh); break;
                    case "MergeVertices": MergeVertices(mesh); break;
                    case "SplitEdge": SplitEdge(mesh); break;
                    case "MergeEdges": MergeEdges(mesh); break;
                    case "SplitSegment": SplitSegment(mesh); break;
                    case "MergeSegments": MergeSegments(mesh); break;
                    case "SplitPoly": SplitPoly(mesh); break;
                    case "MergePolys": MergePolys(mesh); break;
                    case "SplitElement": SplitElement(mesh); break;
                    case "MergeElements":
                    {
                        var other = Pick(_meshes);
                        Expect(other != mesh, () => mesh.Element.Merge(other.Element));
                        if (other == mesh) break;

                        mesh.Triangles.AddRange(other.Triangles);
                        mesh.Lines.AddRange(other.Lines);
                        foreach (var (vertex, position) in other.Positions) mesh.Positions.Add(vertex, position);
                        _meshes.Remove(other);
                        break;
                    }
                    case "Weld": Weld(mesh); break;
                    case "Restore": Restore(mesh); break;
                    case "EditTogether": EditTogether(mesh); break;
                }
            }

            private void EditTogether(Mesh mesh)
            {
                var context = _context;

                using (mesh.Element.Edit())
                {
                    _isTogether = true;

                    for (int i = _random.Next(2, 7); i > 0 && mesh.Triangles.Count > 0; i--)
                    {
                        var step = Pick(_steps);
                        _context += $", {step}";
                        Apply(mesh, step);
                        if (_isLast) CompareSearch();
                    }

                    _isTogether = false;
                }

                Finish(mesh);
                _context = context;
            }

            // Create
            private void CreatePoly(Mesh mesh)
            {
                var origin = new Vector3(_random.Next(20), _random.Next(20), _random.Next(20));
                var corners = new[]
                {
                    origin, origin + Vector3.UnitY, origin + new Vector3(1f, 1f, 0f), origin + Vector3.UnitX,
                };

                var poly = mesh.Element.CreatePoly(corners);
                foreach (var (vertex, position) in poly.Vertices.Zip(corners)) mesh.Positions.Add(vertex, position);
                AddTriangles(mesh, poly.Vertices, poly.Faces);
                for (int i = 0; i < 4; i++)
                    mesh.Lines.Add(new Line(poly.Segments[i], poly.Vertices[i], poly.Vertices[(i + 1) % 4]));
            }

            private void AddFace(Mesh mesh)
            {
                var sides = mesh.Sides;
                var (from, to) = PickMostly(sides.ToList(), side => !sides.Contains((side.To, side.From)));
                var isPossible = !sides.Contains((to, from));

                // It sometimes reaches over to a Vertex that is there already, which can join two Polys.
                var isNew = _random.Next(2) == 0;
                var third = isNew ? mesh.Element.CreateVertex(mesh.Positions[from] + Vector3.UnitZ) : PickVertex(mesh);
                var isOutline = third != from && third != to;
                isPossible &= isOutline && !sides.Contains((from, third)) && !sides.Contains((third, to));

                Face face = null;
                Expect(isPossible, () => face = mesh.Element.CreateFace(to, from, third));

                if (isPossible)
                {
                    mesh.Positions[third] = third.Position;
                    AddTriangles(mesh, new[] { to, from, third }, new[] { face });
                }
                else if (isNew) third.Dispose();
            }

            // Takes two Faces away and fills the same outline in the same edit, which can turn the Edge between them.
            private void Refill(Mesh mesh)
            {
                var sides = mesh.Sides;
                var (from, to) = PickMostly(sides.ToList(), side => sides.Contains((side.To, side.From)));
                var first = mesh.Triangles.Single(each => each.Sides.Contains((from, to)));
                var second = mesh.Triangles.SingleOrDefault(each => each.Sides.Contains((to, from)));
                if (second == null) return;

                var outline = new[] { from, second.GetOther(from, to), to, first.GetOther(from, to) };
                if (outline[1] == outline[3]) return;

                var isFilled = false;
                var faces = Array.Empty<Face>();

                using (mesh.Element.Edit())
                {
                    first.Face.Dispose();
                    second.Face.Dispose();
                    isFilled = mesh.Element.TryCreateFaces(outline, out faces);
                }

                mesh.RemoveTriangles(triangle => triangle == first || triangle == second);
                if (isFilled) AddTriangles(mesh, outline, faces);
                Finish(mesh);
            }

            // How an outline was divided can only be read from the result. It has to have the same sides.
            private void AddTriangles(Mesh mesh, IReadOnlyList<Vertex> outline, IEnumerable<Face> faces)
            {
                var added = faces.Select(face => new Triangle(face)).ToList();
                var sides = added.SelectMany(triangle => triangle.Sides).ToList();
                var border = sides.Where(side => !sides.Contains((side.To, side.From)));
                var expected = outline.Select((vertex, i) => (vertex, outline[(i + 1) % outline.Count]));

                Assert.That(added, Has.Count.EqualTo(outline.Count - 2), _context);
                Assert.That(border, Is.EquivalentTo(expected), _context);
                mesh.Triangles.AddRange(added);
            }

            private void CreateSegment(Mesh mesh)
            {
                var vertices = new List<Vertex> { PickVertex(mesh) };
                var length = _random.Next(1, 5);
                while (vertices.Count <= length) vertices.Add(Pick(mesh.GetNeighbors(vertices[^1])));

                var pairs = vertices.Zip(vertices.Skip(1)).ToList();
                var isPossible = pairs.All(pair => mesh.GetLine(pair) == null)
                    && pairs.Select(pair => pair.First.GetHashCode() ^ pair.Second.GetHashCode()).Distinct().Count()
                    == pairs.Count;
                Segment segment = null;
                Expect(isPossible, () => segment = mesh.Element.CreateSegment(vertices.ToArray()));
                if (isPossible) mesh.Lines.Add(new Line(segment, vertices.ToArray()));
            }

            // Move and remove
            private void Move(Mesh mesh)
            {
                var offset = new Vector3(_random.Next(-2, 3), _random.Next(-2, 3), 0.5f);
                var vertex = PickVertex(mesh);

                // Which Poly it is in is only settled when the edit ends.
                switch (_random.Next(_isTogether ? 3 : 4))
                {
                    case 0:
                        vertex.Move(offset);
                        MoveAll(vertex);
                        break;
                    case 1:
                        var triangle = Pick(mesh.Triangles);
                        triangle.Face.Move(offset);
                        MoveAll(triangle.Vertices);
                        break;
                    case 2:
                        if (mesh.Lines.Count == 0) break;
                        var line = Pick(mesh.Lines);
                        line.Segment.Move(offset);
                        MoveAll(line.Vertices.Distinct().ToArray());
                        break;
                    case 3:
                        vertex.Poly.Move(offset);
                        MoveAll(mesh.GetPieces().Single(piece => piece.Contains(vertex)).ToArray());
                        break;
                }

                void MoveAll(params Vertex[] vertices)
                {
                    foreach (var each in vertices) mesh.Positions[each] += offset;
                }
            }

            private void Remove(Mesh mesh, Predicate<Triangle> isGone, MeshPart part)
            {
                part.Dispose();
                mesh.RemoveTriangles(isGone);
                Finish(mesh);
            }

            // Every later step needs something to work on.
            private void Finish(Mesh mesh)
            {
                if (_isTogether || mesh.Triangles.Count > 0)
                {
                    Repair(mesh);
                    return;
                }

                Assert.That(mesh.Element.Polys, Is.Empty, _context);
                mesh.Element.Dispose();
                _meshes.Remove(mesh);
                if (_meshes.Count == 0) Create();
            }

            // Split and merge
            private void SplitVertex(Mesh mesh)
            {
                var vertex = PickMostly(mesh.Positions.Keys.ToList(), each => mesh.GetUsers(each).Count > 1);
                var users = mesh.GetUsers(vertex);
                var taken = users.OrderBy(_ => _random.Next()).Take(_random.Next(1, users.Count + 1)).ToList();
                var isPossible = taken.Count < users.Count;
                Vertex added = null;
                Expect(isPossible, () => added = vertex.Split(taken.Select(each => each.Face).ToArray()));
                if (isPossible) Separate(mesh, taken, new Dictionary<Vertex, Vertex> { [vertex] = added });
            }

            // An Edge whose Faces all go moves with them. One between both sides stays and leaves a copy.
            private void Separate(Mesh mesh, List<Triangle> taken, Dictionary<Vertex, Vertex> copies)
            {
                var added = new List<Line>();

                foreach (var line in mesh.Lines)
                {
                    var copied = new List<(Vertex Start, Vertex End)>();

                    for (int i = 0; i < line.Links.Count; i++)
                    {
                        var link = line.Links[i];
                        if (!copies.ContainsKey(link.Start) && !copies.ContainsKey(link.End)) continue;

                        var users = mesh.Triangles.Where(each => each.Has(link.Start, link.End)).ToList();
                        var copy = (GetCopy(link.Start), GetCopy(link.End));
                        if (users.Count > 0 && users.All(taken.Contains)) line.Links[i] = copy;
                        else if (users.Any(taken.Contains)) copied.Add(copy);
                    }

                    foreach (var run in GetRuns(copied)) added.Add(new Line(null, run));
                }

                foreach (var pair in mesh.Kept.ToList())
                {
                    var users = mesh.Triangles.Where(each => each.Has(pair.From, pair.To)).ToList();
                    if (users.Count == 0 || !users.All(taken.Contains)) continue;
                    mesh.Kept.Remove(pair);
                    mesh.Kept.Add((GetCopy(pair.From), GetCopy(pair.To)));
                }

                foreach (var triangle in taken) _exchanged.UnionWith(triangle.Sides);
                foreach (var triangle in taken) triangle.Exchange(GetCopy);
                foreach (var (vertex, copy) in copies) mesh.Positions.Add(copy, mesh.Positions[vertex]);
                foreach (var line in added) line.Segment = GetEdge(line.Links[0].Start, line.Links[0].End).Segment;
                Repair(mesh);
                mesh.Lines.AddRange(added);

                Vertex GetCopy(Vertex vertex) => copies.TryGetValue(vertex, out var copy) ? copy : vertex;
            }

            private void MergeVertices(Mesh mesh)
            {
                var (vertex, other) = (PickVertex(mesh), PickVertex(mesh));
                var isPossible = vertex != other && CanExchange(mesh.Triangles, each => each == other ? vertex : each);
                Expect(isPossible, () => vertex.Merge(other));
                if (!isPossible) return;

                Absorb(mesh, vertex, other);
                Repair(mesh);
            }

            private static bool CanExchange(IEnumerable<Triangle> triangles, Func<Vertex, Vertex> exchange)
            {
                var sides = new HashSet<(Vertex, Vertex)>();

                return triangles.All(triangle =>
                {
                    var (a, b, c) = (exchange(triangle.Vertices[0]), exchange(triangle.Vertices[1]),
                        exchange(triangle.Vertices[2]));
                    return a != b && b != c && c != a
                        && sides.Add((a, b)) && sides.Add((b, c)) && sides.Add((c, a));
                });
            }

            // Where both had an Edge to the same Vertex, the one that stays keeps its line. It goes into the line of
            // the other one when it had none.
            private static void Absorb(Mesh mesh, Vertex vertex, Vertex other)
            {
                mesh.GetLine((vertex, other))?.Cut(vertex, other);
                foreach (var neighbor in mesh.GetNeighbors(other))
                    if (mesh.GetLine((vertex, neighbor)) != null) mesh.GetLine((other, neighbor))?.Cut(other, neighbor);

                mesh.ExchangeKept(other, vertex);
                foreach (var line in mesh.Lines) line.Exchange(other, vertex);
                foreach (var triangle in mesh.Triangles) triangle.Exchange(each => each == other ? vertex : each);
            }

            // The first one of the list takes in what comes later and is near, and drops the triangles between them.
            private void Weld(Mesh mesh)
            {
                var (radius, isTogether) = (Pick(new[] { 0f, 0.5f, 1f, 1.5f }), _isTogether);
                var vertices = mesh.Positions.Keys.OrderBy(_ => _random.Next()).ToArray();
                if (_random.Next(3) > 0) vertices = vertices.Take(_random.Next(1, 6)).ToArray();
                var count = mesh.Element.Weld(vertices, radius);
                var expected = 0;
                (_isTogether, _isWelding) = (true, true);

                for (var before = -1; before < expected;)
                {
                    before = expected;

                    for (int i = 0; i < vertices.Length; i++)
                    {
                        for (int j = i + 1; j < vertices.Length; j++)
                            if (TryWeld(vertices[i], vertices[j])) expected++;
                    }
                }

                _isTogether = isTogether;
                Assert.That(count, Is.EqualTo(expected), _context);
                Finish(mesh);
                _isWelding = false;
                foreach (var line in mesh.Lines)
                    line.Segment ??= GetEdge(line.Links[0].Start, line.Links[0].End).Segment;

                bool TryWeld(Vertex vertex, Vertex other)
                {
                    if (!mesh.Positions.TryGetValue(vertex, out var position)) return false;
                    if (!mesh.Positions.TryGetValue(other, out var otherPosition)) return false;
                    if (Vector3.Distance(position, otherPosition) > radius) return false;

                    var rest = mesh.Triangles.Where(triangle => !triangle.Has(vertex, other));
                    if (!CanExchange(rest, each => each == other ? vertex : each)) return false;

                    mesh.RemoveTriangles(triangle => triangle.Has(vertex, other));
                    Absorb(mesh, vertex, other);
                    mesh.Positions.Remove(other);
                    Repair(mesh);
                    mesh.Positions.TryAdd(vertex, position);
                    return true;
                }
            }

            private void SplitEdge(Mesh mesh)
            {
                var (from, to) = PickMostly(mesh.Sides.Concat(mesh.Kept).ToList(), mesh.Kept.Contains);
                var edge = GetEdge(from, to);
                (from, to) = (edge.From, edge.To);
                var users = mesh.Triangles.Where(triangle => triangle.Has(from, to)).ToList();
                var apexes = users.Select(triangle => triangle.GetOther(from, to)).Distinct();
                var isPossible = apexes.Count() == users.Count;
                Edge added = null;
                Expect(isPossible, () => added = edge.Split(0.25f));
                if (!isPossible) return;

                var middle = edge.To;
                mesh.Positions.Add(middle, Vector3.Lerp(mesh.Positions[from], mesh.Positions[to], 0.25f));
                mesh.GetLine((from, to))?.Insert(from, to, middle);
                _exchanged.Add((from, to));
                if (mesh.Kept.Remove((from, to)) | mesh.Kept.Remove((to, from)))
                    mesh.Kept.UnionWith(new[] { (from, middle), (middle, to) });

                // The Face that is there already keeps the side of From.
                foreach (var triangle in users)
                {
                    var apex = triangle.GetOther(from, to);
                    var half = new Triangle(added.Faces.Single(face => face.Vertices.Contains(apex)))
                    {
                        Vertices = triangle.Vertices.ToArray(), Material = triangle.Material,
                    };
                    half.Exchange(vertex => vertex == from ? middle : vertex);
                    triangle.Exchange(vertex => vertex == to ? middle : vertex);
                    mesh.Triangles.Add(half);
                }
            }

            private void MergeEdges(Mesh mesh)
            {
                var (start, middle, end) = PickPath();
                var before = mesh.GetNeighbors(end);
                var gone = mesh.Triangles.Where(triangle => triangle.Has(middle, end)).ToList();
                var rest = mesh.Triangles.Except(gone).ToList();

                var isPossible = CanMerge(start, middle, end);
                Expect(isPossible, () => GetEdge(start, middle).Merge(GetEdge(middle, end)));
                if (!isPossible) return;

                // Across a Face that uses both, this Edge takes the place of the one that was there.
                var line = mesh.GetLine((start, middle));
                if (line != null) mesh.GetLine((start, end))?.Cut(start, end);
                _exchanged.Add((start, end));

                foreach (var neighbor in mesh.GetNeighbors(middle))
                {
                    if (neighbor == end || (neighbor != start && before.Contains(neighbor)))
                        mesh.GetLine((middle, neighbor))?.Cut(middle, neighbor);
                }

                foreach (var each in mesh.Lines) each.Exchange(middle, end);
                mesh.RemoveTriangles(gone.Contains);
                mesh.ExchangeKept(middle, end);
                foreach (var triangle in rest) triangle.Exchange(vertex => vertex == middle ? end : vertex);
                Finish(mesh);

                // Most ways over a Vertex do not fit, so some more are tried.
                (Vertex, Vertex, Vertex) PickPath()
                {
                    for (int i = 0; ; i++)
                    {
                        var over = PickVertex(mesh);
                        var ends = mesh.GetNeighbors(over).OrderBy(_ => _random.Next()).Take(2).ToArray();
                        if (ends.Length < 2) continue;
                        if (i >= 8 || CanMerge(ends[0], over, ends[1])) return (ends[0], over, ends[1]);
                    }
                }

                bool CanMerge(Vertex first, Vertex over, Vertex last)
                {
                    var left = mesh.Triangles.Where(triangle => !triangle.Has(over, last)).ToList();
                    var isUnused = !mesh.Triangles.Any(each => each.Has(first, over));

                    return (isUnused || left.Any(each => each.Has(first, over) || each.Has(first, last)))
                        && CanExchange(left, vertex => vertex == over ? last : vertex);
                }
            }

            private void SplitSegment(Mesh mesh)
            {
                if (mesh.Lines.Count == 0) return;
                var line = PickMostly(mesh.Lines, each => each.Links.Count > 1);
                var vertex = _random.Next(4) > 0 ? Pick(line.Vertices) : PickVertex(mesh);
                var count = line.Links.FindIndex(link => link.End == vertex) + 1;
                var isPossible = count > 0 && count < line.Links.Count;
                Segment added = null;
                Expect(isPossible, () => added = line.Segment.Split(vertex));
                if (!isPossible) return;

                mesh.Lines.Add(new Line(added, line.Links.Skip(count)));
                line.Links.RemoveRange(count, line.Links.Count - count);
            }

            private void MergeSegments(Mesh mesh)
            {
                if (mesh.Lines.Count == 0) return;
                var line = Pick(mesh.Lines);
                var other = PickMostly(mesh.Lines, each => each != line && GetMerged(each) != null);
                var merged = other == line ? null : GetMerged(other);
                Expect(merged != null, () => line.Segment.Merge(other.Segment));
                if (merged == null) return;

                line.Links = merged.ToList();
                mesh.Lines.Remove(other);

                IEnumerable<(Vertex, Vertex)> GetMerged(Line each)
                {
                    var (from, to) = (line.Vertices[0], line.Vertices[^1]);
                    var (start, end) = (each.Vertices[0], each.Vertices[^1]);
                    var turned = each.Links.Select(link => (link.End, link.Start)).Reverse();
                    if (to == start) return line.Links.Concat(each.Links);
                    if (to == end) return line.Links.Concat(turned);
                    if (from == end) return each.Links.Concat(line.Links);
                    return from == start ? turned.Concat(line.Links) : null;
                }
            }

            private void SplitPoly(Mesh mesh)
            {
                var pieces = mesh.GetPieces();
                var piece = PickMostly(pieces, each => each.Count > 3);
                var all = mesh.Triangles.Where(triangle => piece.Contains(triangle.Vertices[0])).ToList();
                var count = _random.Next(1, all.Count + 1);
                var taken = new List<Triangle> { Pick(all) };

                while (taken.Count < count)
                {
                    var rest = all.Except(taken).ToList();
                    taken.Add(PickMostly(rest, each => taken.Any(own => own.Vertices.Any(each.Has))));
                }

                var isPossible = count < all.Count && Mesh.GetPieces(taken).Count == 1;
                Poly added = null;
                var poly = all[0].Face.Poly;
                Expect(isPossible, () => added = poly.Split(taken.Select(triangle => triangle.Face).ToArray()));
                if (!isPossible) return;

                Assert.That(added.Faces, Is.EquivalentTo(taken.Select(triangle => triangle.Face)), _context);

                // Which copy stands for which Vertex can only be read from the result.
                var rests = all.Except(taken).ToList();
                var copies = taken
                    .SelectMany(triangle => triangle.Vertices.Zip(triangle.Face.Vertices)).Distinct()
                    .Where(pair => rests.Any(triangle => triangle.Has(pair.First)))
                    .ToDictionary(pair => pair.First, pair => pair.Second);
                Separate(mesh, taken, copies);
            }

            private void MergePolys(Mesh mesh)
            {
                var pieces = mesh.GetPieces();
                var pairs = new Dictionary<Vertex, Vertex>();
                var (piece, other) = (Pick(pieces), Pick(pieces));

                for (int i = 0; i < 8 && (piece == other || GetPairs().Count == 0); i++)
                    (piece, other) = (Pick(pieces), Pick(pieces));

                if (piece != other) pairs = GetPairs();
                var isPossible = pairs.Count > 0
                    && CanExchange(mesh.Triangles, vertex => pairs.TryGetValue(vertex, out var kept) ? kept : vertex);
                Expect(isPossible, () => piece[0].Poly.Merge(other[0].Poly));
                if (!isPossible) return;

                foreach (var (removed, kept) in pairs) Absorb(mesh, kept, removed);
                Repair(mesh);

                Dictionary<Vertex, Vertex> GetPairs()
                {
                    var own = piece[0].Poly.Vertices;
                    return other[0].Poly.Vertices
                        .Select(vertex => (vertex, Nearest: own.OrderBy(each => Distance(each, vertex)).First()))
                        .Where(pair => Distance(pair.vertex, pair.Nearest) <= 1e-4f)
                        .ToDictionary(pair => pair.vertex, pair => pair.Nearest);
                }

                static float Distance(Vertex vertex, Vertex other) =>
                    Vector3.Distance(vertex.Position, other.Position);
            }

            private void SplitElement(Mesh mesh)
            {
                var pieces = mesh.GetPieces();
                var taken = pieces.Take(_random.Next(1, pieces.Count + 1)).ToList();
                var isPossible = taken.Count < pieces.Count;
                Element added = null;
                Expect(isPossible, () => added = mesh.Element.Split(taken.Select(piece => piece[0].Poly).ToArray()));
                if (!isPossible) return;

                var vertices = taken.SelectMany(piece => piece).ToHashSet();
                var other = new Mesh { Element = added };
                other.Triangles.AddRange(mesh.Triangles.Where(triangle => vertices.Contains(triangle.Vertices[0])));
                other.Lines.AddRange(mesh.Lines.Where(line => vertices.Contains(line.Vertices[0])));
                mesh.Triangles.RemoveAll(other.Triangles.Contains);
                mesh.Lines.RemoveAll(other.Lines.Contains);

                foreach (var vertex in vertices)
                {
                    mesh.Positions.Remove(vertex, out var position);
                    other.Positions.Add(vertex, position);
                }

                _meshes.Add(other);
            }

            private void Restore(Mesh mesh)
            {
                var (element, restored) = (mesh.Element, _model.CreateElement(mesh.Element.Save()));
                var vertices = Map(GetVertices(element), GetVertices(restored));
                var faces = Map(GetFaces(element), GetFaces(restored));
                var segments = Map(GetSegments(element), GetSegments(restored));

                foreach (var triangle in mesh.Triangles)
                {
                    triangle.Face = faces[triangle.Face];
                    triangle.Exchange(vertex => vertices[vertex]);
                }

                foreach (var line in mesh.Lines)
                {
                    line.Segment = segments[line.Segment];
                    line.Links = line.Links.Select(link => (vertices[link.Start], vertices[link.End])).ToList();
                }

                mesh.Positions = mesh.Positions.ToDictionary(pair => vertices[pair.Key], pair => pair.Value);
                mesh.Element = restored;
                element.Dispose();
                foreach (var edge in GetEdges(restored).Take(4)) _pins.Add(new EdgePin(edge, 0.3f));

                static Dictionary<T, T> Map<T>(T[] from, T[] to) =>
                    from.Zip(to).ToDictionary(pair => pair.First, pair => pair.Second);
            }

            // Takes out what no triangle uses any more. A line that came apart keeps one of its longest pieces.
            private void Repair(Mesh mesh)
            {
                if (!_isTogether) mesh.Kept.Clear();
                var sides = mesh.Sides.Concat(mesh.Kept).ToHashSet();
                var used = sides.SelectMany(side => new[] { side.From, side.To }).ToHashSet();
                foreach (var vertex in mesh.Positions.Keys.Where(vertex => !used.Contains(vertex)).ToList())
                    mesh.Positions.Remove(vertex);

                foreach (var line in mesh.Lines.ToList())
                {
                    line.Links.RemoveAll(link =>
                        !sides.Contains((link.Start, link.End)) && !sides.Contains((link.End, link.Start)));
                    var runs = GetRuns(line.Links);

                    if (runs.Count == 0)
                    {
                        Assert.That(line.Segment?.IsDisposed ?? true, Is.True, _context);
                        mesh.Lines.Remove(line);
                        continue;
                    }

                    // Of pieces that are equally long, the one with the first link stays, or else the next one.
                    var kept = runs.Count == 1 ? runs[0]
                        : _isWelding ? runs.OrderByDescending(run => run.Count)
                            .ThenByDescending(run => run.Contains(line.Links[0])).First()
                        : runs.FirstOrDefault(IsKept);
                    Assert.That(kept, Is.Not.Null, _context);
                    Assert.That(kept.Count, Is.EqualTo(runs.Max(run => run.Count)), _context);
                    line.Links = kept;
                    foreach (var run in runs)
                    {
                        if (run == kept) continue;
                        var segment = _isWelding ? null : GetEdge(run[0].Start, run[0].End).Segment;
                        mesh.Lines.Add(new Line(segment, run));
                    }

                    bool IsKept(List<(Vertex Start, Vertex End)> run) =>
                        GetEdge(run[0].Start, run[0].End).Segment == line.Segment;
                }
            }

            // Cuts a line wherever one link does not go on from the one before. A closed one has no first link.
            private static List<List<(Vertex Start, Vertex End)>> GetRuns(List<(Vertex Start, Vertex End)> links)
            {
                var runs = new List<List<(Vertex Start, Vertex End)>>();
                if (links.Count == 0) return runs;

                var first = links.FindIndex(link => !IsJoined(links.IndexOf(link)));
                var isClosed = links[0].Start == links[^1].End;
                if (first < 0 || !isClosed) first = 0;

                for (int i = 0; i < links.Count; i++)
                {
                    var index = (first + i) % links.Count;
                    if (i == 0 || !IsJoined(index)) runs.Add(new List<(Vertex, Vertex)>());
                    runs[^1].Add(links[index]);
                }

                return runs;

                bool IsJoined(int index) => links[(index + links.Count - 1) % links.Count].End == links[index].Start;
            }

            private void Expect(bool isPossible, Action edit)
            {
                if (isPossible)
                {
                    edit();
                    return;
                }

                var before = _meshes.Select(mesh => Describe(mesh.Element)).ToArray();
                Assert.That(() => edit(), Throws.InstanceOf<InvalidOperationException>()
                    .Or.InstanceOf<ArgumentException>(), _context);
                Assert.That(_meshes.Select(mesh => Describe(mesh.Element)), Is.EqualTo(before), _context);
            }

            // Compare
            private void Compare(
                Dictionary<(Vertex, Vertex), Edge> edges, Dictionary<Vertex, (Poly, int)> polys, bool isTogether)
            {
                // What was joined and came apart in one edit can be in another Poly.
                if (isTogether) polys.Clear();
                Assert.That(_model.Elements, Is.EquivalentTo(_meshes.Select(mesh => mesh.Element)), _context);

                foreach (var mesh in _meshes)
                {
                    AssertSound(mesh.Element, _context);
                    Assert.That(GetVertices(mesh.Element), Is.EquivalentTo(mesh.Positions.Keys), _context);
                    foreach (var (vertex, position) in mesh.Positions)
                        Assert.That(Vector3.Distance(vertex.Position, position), Is.LessThan(1e-3f), _context);

                    var faces = mesh.Triangles.Select(triangle => triangle.Face);
                    Assert.That(GetFaces(mesh.Element), Is.EquivalentTo(faces), _context);

                    foreach (var triangle in mesh.Triangles)
                    {
                        Assert.That(new Triangle(triangle.Face).Sides, Is.EquivalentTo(triangle.Sides), _context);
                        Assert.That(triangle.Face.Material, Is.EqualTo(triangle.Material), _context);
                    }

                    var segments = mesh.Lines.Select(line => line.Segment);
                    Assert.That(GetSegments(mesh.Element), Is.EquivalentTo(segments), _context);
                    foreach (var line in mesh.Lines)
                        Assert.That(line.Segment.Vertices, Is.EqualTo(line.Vertices), _context);

                    ComparePolys(mesh, polys);
                }

                // An Edge that joins the same Vertices as before is still the same object.
                foreach (var (ends, edge) in GetEdgesByEnds())
                {
                    if (!edges.TryGetValue(ends, out var old)) continue;
                    if (_exchanged.Contains(ends) || _exchanged.Contains((ends.Item2, ends.Item1))) continue;
                    Assert.That(edge, Is.SameAs(old), _context);
                }

                foreach (var pin in _pins.Where(pin => !pin.IsDisposed))
                {
                    Assert.That(pin.Edge.IsDisposed, Is.False, _context);
                    var position = Vector3.Lerp(pin.Edge.From.Position, pin.Edge.To.Position, pin.Rate);
                    Assert.That(Vector3.Distance(pin.Transform.Position, position), Is.LessThan(1e-3f), _context);
                }
            }

            // Going over every part has to find the same.
            private void CompareSearch()
            {
                var all = _meshes.SelectMany(mesh => mesh.Positions.Values).ToList();
                if (all.Count == 0) return;
                var position = Pick(all) + new Vector3(_random.NextSingle(), _random.NextSingle(), 0.1f);
                var radius = _random.NextSingle() * 2f;
                var elements = _model.Elements;

                Check(_model.FindVertices(position, radius), GetVertices, each => new Simplex3D(each.Position));
                Check(_model.FindEdges(position, radius), GetEdges, GetLine);
                Check(_model.FindFaces(position, radius), GetFaces, GetTriangle);

                var faces = elements.SelectMany(GetFaces).ToArray();
                var shapes = faces.Select(GetTriangle).ToArray();
                var pairs = faces.SelectMany((face, i) => Enumerable.Range(i + 1, faces.Length - i - 1)
                    .Where(j => shapes[i].TryCross(shapes[j], out _)).Select(j => (face, faces[j])));
                Assert.That(_model.FindCollisions().Select(each => (each.Face, each.Other)),
                    Is.EquivalentTo(pairs), _context);

                void Check<T>(IReadOnlyList<T> found, Func<Element, T[]> getParts, Func<T, Simplex3D> getShape)
                {
                    var near = elements.SelectMany(getParts).Where(part => GetDistance(part) <= radius);
                    Assert.That(found, Is.EquivalentTo(near), _context);
                    Assert.That(found.Select(GetDistance), Is.Ordered, _context);

                    float GetDistance(T part) => getShape(part).GetDistance(position);
                }

                static Simplex3D GetLine(Edge edge) => new(edge.From.Position, edge.To.Position);
                static Simplex3D GetTriangle(Face face) =>
                    new(face.Vertices[0].Position, face.Vertices[1].Position, face.Vertices[2].Position);
            }

            private void ComparePolys(Mesh mesh, Dictionary<Vertex, (Poly Poly, int Count)> before)
            {
                var pieces = mesh.GetPieces();
                Assert.That(mesh.Element.Polys, Has.Count.EqualTo(pieces.Count), _context);

                foreach (var piece in pieces)
                {
                    Assert.That(piece[0].Poly.Vertices, Is.EquivalentTo(piece), _context);

                    // A Poly with the same Vertices as before is still the same object.
                    if (!before.TryGetValue(piece[0], out var old) || old.Count != piece.Count) continue;
                    if (piece.All(vertex => before.TryGetValue(vertex, out var each) && each.Poly == old.Poly))
                        Assert.That(piece[0].Poly, Is.SameAs(old.Poly), _context);
                }
            }

            private Dictionary<(Vertex, Vertex), Edge> GetEdgesByEnds()
            {
                var edges = new Dictionary<(Vertex, Vertex), Edge>();
                foreach (var edge in _meshes.SelectMany(mesh => GetEdges(mesh.Element)))
                {
                    edges.Add((edge.From, edge.To), edge);
                    edges.Add((edge.To, edge.From), edge);
                }

                return edges;
            }

            private Dictionary<Vertex, (Poly, int)> GetPolysByVertices() =>
                _meshes.SelectMany(mesh => GetVertices(mesh.Element))
                    .ToDictionary(vertex => vertex, vertex => (vertex.Poly, vertex.Poly.Vertices.Count));

            // Pick
            private Vertex PickVertex(Mesh mesh) => Pick(mesh.Positions.Keys.ToList());
            private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

            // What an edit needs comes up too seldom by chance. The rest still has to come up, to be rejected.
            private T PickMostly<T>(IReadOnlyList<T> items, Func<T, bool> isFit)
            {
                var fitting = items.Where(isFit).ToList();
                return fitting.Count > 0 && _random.Next(4) > 0 ? Pick(fitting) : Pick(items);
            }
        }

        private class Mesh
        {
            public Element Element { get; set; }
            public List<Triangle> Triangles { get; } = new();
            public List<Line> Lines { get; } = new();
            public Dictionary<Vertex, Vector3> Positions { get; set; } = new();
            public HashSet<(Vertex From, Vertex To)> Sides =>
                Triangles.SelectMany(triangle => triangle.Sides).ToHashSet();
            // Edges that lost a Face in the running edit. They can have another one by now.
            public HashSet<(Vertex From, Vertex To)> Kept { get; } = new();


            public List<Triangle> GetUsers(Vertex vertex) =>
                Triangles.Where(triangle => triangle.Has(vertex)).ToList();

            public List<Vertex> GetNeighbors(Vertex vertex) => GetUsers(vertex)
                .SelectMany(triangle => triangle.Vertices)
                .Concat(Kept.Where(pair => pair.From == vertex).Select(pair => pair.To))
                .Concat(Kept.Where(pair => pair.To == vertex).Select(pair => pair.From))
                .Where(each => each != vertex).Distinct().ToList();

            public void RemoveTriangles(Predicate<Triangle> isGone)
            {
                Kept.UnionWith(Triangles.FindAll(isGone).SelectMany(triangle => triangle.Sides));
                Triangles.RemoveAll(isGone);
            }

            public void ExchangeKept(Vertex from, Vertex to)
            {
                var pairs = Kept.Select(pair => (
                    From: pair.From == from ? to : pair.From, To: pair.To == from ? to : pair.To)).ToList();
                Kept.Clear();
                Kept.UnionWith(pairs.Where(pair => pair.From != pair.To));
            }

            public Line GetLine((Vertex, Vertex) ends) => Lines.Find(line =>
                line.Links.Contains(ends) || line.Links.Contains((ends.Item2, ends.Item1)));

            public List<List<Vertex>> GetPieces() => GetPieces(Triangles);

            // Whatever shares a Vertex is one piece.
            public static List<List<Vertex>> GetPieces(IEnumerable<Triangle> triangles)
            {
                var pieces = new List<List<Vertex>>();

                foreach (var triangle in triangles)
                {
                    var touched = pieces.Where(piece => piece.Any(triangle.Has)).ToList();
                    pieces.RemoveAll(touched.Contains);
                    pieces.Add(touched.SelectMany(piece => piece).Union(triangle.Vertices).ToList());
                }

                return pieces;
            }
        }

        private class Triangle
        {
            public Face Face { get; set; }
            public Vertex[] Vertices { get; set; }
            public int Material { get; set; }
            public IEnumerable<(Vertex From, Vertex To)> Sides =>
                Vertices.Select((vertex, i) => (vertex, Vertices[(i + 1) % 3]));


            public Triangle(Face face) => (Face, Vertices, Material) = (face, face.Vertices.ToArray(), face.Material);

            public bool Has(Vertex vertex) => Vertices.Contains(vertex);
            public bool Has(Vertex first, Vertex second) => Has(first) && Has(second);
            public Vertex GetOther(Vertex first, Vertex second) =>
                Vertices.Single(vertex => vertex != first && vertex != second);
            public void Exchange(Func<Vertex, Vertex> exchange) => Vertices = Vertices.Select(exchange).ToArray();
        }

        private class Line
        {
            public Segment Segment { get; set; }
            public List<(Vertex Start, Vertex End)> Links { get; set; }
            public Vertex[] Vertices => Links.Select(link => link.Start).Append(Links[^1].End).ToArray();


            public Line(Segment segment, IEnumerable<(Vertex, Vertex)> links) =>
                (Segment, Links) = (segment, links.ToList());
            public Line(Segment segment, params Vertex[] vertices) : this(segment, vertices.Zip(vertices.Skip(1))) { }

            public void Cut(Vertex first, Vertex second)
            {
                Links.Remove((first, second));
                Links.Remove((second, first));
            }

            public void Exchange(Vertex from, Vertex to) => Links = Links
                .Select(link => (link.Start == from ? to : link.Start, link.End == from ? to : link.End)).ToList();

            public void Insert(Vertex start, Vertex end, Vertex middle) => Links = Links.SelectMany(link =>
                link == (start, end) || link == (end, start)
                    ? new[] { (link.Start, middle), (middle, link.End) } : new[] { link }).ToList();
        }
    }
}
