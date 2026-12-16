using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.Mep;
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
                "CreateQuad", "AddTriangle", "Move", "RemovePoly", "RemoveVertex", "SplitVertex", "MergeVertices",
                "SplitEdge", "MergeEdges", "SplitPoly", "MergePolys", "SplitElement", "MergeElements", "Restore",
            }, history => new Run().Verify(history)), seed);

        // The model knows only outlines: lists of Vertices in order. Whether an edit is possible and what comes of it
        // follows from the directed sides of the outlines, each of which may exist only once.
        private class Run
        {
            private readonly Model _model = new();
            private readonly List<Mesh> _meshes = new();
            private readonly List<EdgePin> _pins = new();
            private Random _random;
            private string _context;


            public void Verify(string[] history)
            {
                try
                {
                    Create();

                    for (int step = 0; step < history.Length; step++)
                    {
                        _context = $"step {step}, {history[step]}";
                        _random = new Random(step * 7919 + history[step].Length);
                        var isLast = step == history.Length - 1;

                        // Earlier steps were verified when they were the last ones.
                        var edges = isLast ? GetEdges() : null;
                        Apply(history[step]);
                        if (isLast) Compare(edges);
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
                CreateGrid(mesh.Element, 2, 2);
                mesh.Outlines.AddRange(
                    mesh.Element.Polys.Select(poly => new Outline { Poly = poly, Vertices = poly.Vertices.ToList() }));
                foreach (var vertex in mesh.Element.Vertices) mesh.Positions.Add(vertex, vertex.Position);
                foreach (var edge in mesh.Element.Edges) _pins.Add(new EdgePin(edge, 0.3f));
                _meshes.Add(mesh);
            }

            private void Apply(string action)
            {
                var mesh = Pick(_meshes);
                var element = mesh.Element;

                switch (action)
                {
                    case "CreateQuad":
                    {
                        var origin = new Vector3(_random.Next(20), _random.Next(20), _random.Next(20));
                        var poly = element.CreatePoly(
                            origin, origin + Vector3.UnitY, origin + new Vector3(1f, 1f, 0f), origin + Vector3.UnitX);
                        foreach (var vertex in poly.Vertices) mesh.Positions.Add(vertex, vertex.Position);
                        mesh.Outlines.Add(new Outline { Poly = poly, Vertices = poly.Vertices.ToList() });
                        break;
                    }
                    case "AddTriangle":
                    {
                        var (from, to) = Pick(mesh.Sides.ToList());
                        var added = element.CreateVertex(mesh.Positions[from] + Vector3.UnitZ);
                        var isPossible = !mesh.Sides.Contains((to, from));
                        Poly poly = null;
                        Expect(isPossible, () => poly = element.CreatePoly(to, from, added));

                        if (!isPossible)
                        {
                            added.Dispose();
                            break;
                        }

                        mesh.Positions.Add(added, added.Position);
                        mesh.Outlines.Add(new Outline { Poly = poly, Vertices = new List<Vertex> { to, from, added } });
                        break;
                    }
                    case "Move":
                    {
                        var vertex = Pick(mesh.Positions.Keys.ToList());
                        var offset = new Vector3(_random.Next(-2, 3), _random.Next(-2, 3), 0.5f);
                        vertex.Move(offset);
                        mesh.Positions[vertex] += offset;
                        break;
                    }
                    case "RemovePoly":
                    {
                        if (mesh.Outlines.Count < 3) break;
                        var outline = Pick(mesh.Outlines);
                        outline.Poly.Dispose();
                        mesh.Outlines.Remove(outline);
                        mesh.Forget();
                        break;
                    }
                    case "RemoveVertex":
                    {
                        var vertex = Pick(mesh.Positions.Keys.ToList());
                        if (mesh.Outlines.All(outline => outline.Vertices.Contains(vertex))) break;
                        vertex.Dispose();
                        mesh.Outlines.RemoveAll(outline => outline.Vertices.Contains(vertex));
                        mesh.Forget();
                        break;
                    }
                    case "SplitVertex":
                    {
                        var vertex = PickMostly(mesh.Positions.Keys.ToList(),
                            each => mesh.Outlines.Count(outline => outline.Vertices.Contains(each)) > 1);
                        var users = mesh.Outlines.Where(outline => outline.Vertices.Contains(vertex)).ToList();
                        var taken = users.Take(_random.Next(1, users.Count + 1)).ToList();
                        Vertex added = null;
                        var isPossible = taken.Count < users.Count;
                        Expect(isPossible, () => added = vertex.Split(taken.Select(o => o.Poly).ToArray()));
                        if (!isPossible) break;

                        mesh.Positions.Add(added, mesh.Positions[vertex]);
                        foreach (var outline in taken) outline.Replace(vertex, added);
                        break;
                    }
                    case "MergeVertices":
                    {
                        var vertex = Pick(mesh.Positions.Keys.ToList());
                        var other = Pick(mesh.Positions.Keys.ToList());
                        var sides = mesh.Sides.Select(side => (
                            From: side.From == other ? vertex : side.From,
                            To: side.To == other ? vertex : side.To)).ToList();
                        var isPossible = vertex != other && sides.Distinct().Count() == sides.Count
                            && !mesh.Outlines.Any(o => o.Vertices.Contains(vertex) && o.Vertices.Contains(other));
                        Expect(isPossible, () => vertex.Merge(other));
                        if (!isPossible) break;

                        foreach (var outline in mesh.Outlines) outline.Replace(other, vertex);
                        mesh.Forget();
                        break;
                    }
                    case "SplitEdge":
                    {
                        var (from, to) = Pick(mesh.Sides.ToList());
                        var edge = GetEdge(from, to);
                        var (start, end) = (edge.From, edge.To);
                        edge.Split(0.25f);
                        var added = edge.To;

                        mesh.Positions.Add(added, Vector3.Lerp(mesh.Positions[start], mesh.Positions[end], 0.25f));
                        foreach (var outline in mesh.Outlines) outline.Insert(start, end, added);
                        break;
                    }
                    case "MergeEdges":
                    {
                        var vertex = PickMostly(
                            mesh.Positions.Keys.ToList(), each => mesh.GetNeighbors(each).Count == 2);
                        var neighbors = mesh.GetNeighbors(vertex);
                        var (kept, removed) = (neighbors[0], neighbors[1]);
                        var isPossible = neighbors.Count == 2
                            && !mesh.Sides.Contains((kept, removed)) && !mesh.Sides.Contains((removed, kept))
                            && mesh.Outlines.All(o => !o.Vertices.Contains(vertex) || o.Vertices.Count > 3);
                        Expect(isPossible, () => GetEdge(kept, vertex).Merge(GetEdge(vertex, removed)));
                        if (!isPossible) break;

                        foreach (var outline in mesh.Outlines) outline.Vertices.Remove(vertex);
                        mesh.Forget();
                        break;
                    }
                    case "SplitPoly":
                    {
                        var outline = PickMostly(mesh.Outlines, each => each.Vertices.Count > 3);
                        var (count, start) = (outline.Vertices.Count, _random.Next(outline.Vertices.Count));
                        var length = _random.Next(1, count);
                        var (first, second) = (outline.Vertices[start], outline.Vertices[(start + length) % count]);
                        var isPossible = !mesh.Sides.Contains((first, second)) && !mesh.Sides.Contains((second, first));
                        Poly added = null;
                        Expect(isPossible, () => added = outline.Poly.Split(first, second));
                        if (!isPossible) break;

                        var turned = outline.Vertices.Skip(start).Concat(outline.Vertices.Take(start)).ToList();
                        outline.Vertices = turned.Take(length + 1).ToList();
                        mesh.Outlines.Add(new Outline
                        {
                            Poly = added,
                            Vertices = turned.Skip(length).Append(first).ToList(),
                        });
                        break;
                    }
                    case "MergePolys":
                    {
                        var sides = mesh.Sides;
                        var (from, to) = PickMostly(sides.ToList(), side => sides.Contains((side.To, side.From)));
                        var outline = mesh.Outlines.Single(o => o.Sides.Contains((from, to)));
                        var other = mesh.Outlines.SingleOrDefault(o => o.Sides.Contains((to, from)))
                            ?? Pick(mesh.Outlines);
                        var merged = outline == other ? null : Join(outline, other);
                        Expect(merged != null, () => outline.Poly.Merge(other.Poly));
                        if (merged == null) break;

                        outline.Vertices = merged;
                        mesh.Outlines.Remove(other);
                        mesh.Forget();
                        break;
                    }
                    case "SplitElement":
                    {
                        var taken = mesh.Outlines.Take(_random.Next(1, mesh.Outlines.Count + 1)).ToList();
                        var isPossible = taken.Count < mesh.Outlines.Count;
                        Element added = null;
                        Expect(isPossible, () => added = element.Split(taken.Select(o => o.Poly).ToArray()));
                        if (!isPossible) break;

                        var other = new Mesh { Element = added };
                        mesh.Outlines.RemoveAll(taken.Contains);
                        other.Outlines.AddRange(taken);

                        // Which copy stands for which Vertex can only be read from the result.
                        foreach (var each in taken)
                        {
                            for (int i = 0; i < each.Vertices.Count; i++)
                            {
                                var isShared = mesh.Outlines.Any(o => o.Vertices.Contains(each.Vertices[i]));
                                if (!isShared) continue;
                                var copy = each.Poly.Vertices[each.Poly.Vertices.ToList().FindIndex(v =>
                                    !mesh.Positions.ContainsKey(v) && v.Position == mesh.Positions[each.Vertices[i]])];
                                other.Positions[copy] = mesh.Positions[each.Vertices[i]];
                                each.Vertices[i] = copy;
                            }
                        }

                        foreach (var vertex in taken.SelectMany(o => o.Vertices).Where(mesh.Positions.ContainsKey))
                            other.Positions[vertex] = mesh.Positions[vertex];
                        mesh.Forget();
                        _meshes.Add(other);
                        break;
                    }
                    case "MergeElements":
                    {
                        var other = Pick(_meshes);
                        Expect(other != mesh, () => element.Merge(other.Element));
                        if (other == mesh) break;

                        mesh.Outlines.AddRange(other.Outlines);
                        foreach (var (vertex, position) in other.Positions) mesh.Positions.Add(vertex, position);
                        _meshes.Remove(other);
                        break;
                    }
                    case "Restore":
                    {
                        var restored = _model.CreateElement(element.Save());
                        var vertices = element.Vertices.ToDictionary(v => v, v => restored.Vertices[v.Index]);
                        foreach (var outline in mesh.Outlines)
                        {
                            outline.Poly = restored.Polys[outline.Poly.Index];
                            outline.Vertices = outline.Vertices.Select(vertex => vertices[vertex]).ToList();
                        }

                        mesh.Positions = mesh.Positions.ToDictionary(pair => vertices[pair.Key], pair => pair.Value);
                        mesh.Element = restored;
                        element.Dispose();
                        foreach (var edge in restored.Edges.Take(4)) _pins.Add(new EdgePin(edge, 0.3f));
                        break;
                    }
                }
            }

            // Cancels the sides both outlines share and follows the rest, which has to be one closed way.
            private static List<Vertex> Join(Outline outline, Outline other)
            {
                var all = outline.Sides.Concat(other.Sides).ToList();
                var rest = all.Where(side => !all.Contains((side.To, side.From))).ToList();
                if (rest.Count == all.Count || rest.Count < 3) return null;
                if (rest.Select(side => side.From).Distinct().Count() != rest.Count) return null;

                var result = new List<Vertex> { rest[0].From };
                while (result.Count <= rest.Count)
                {
                    var next = rest.Single(side => side.From == result[result.Count - 1]).To;
                    if (next == result[0]) break;
                    result.Add(next);
                }

                return result.Count == rest.Count ? result : null;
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

            private void Compare(Dictionary<(Vertex, Vertex), Edge> before)
            {
                Assert.That(_model.Elements, Is.EquivalentTo(_meshes.Select(mesh => mesh.Element)), _context);

                foreach (var mesh in _meshes)
                {
                    AssertSound(mesh.Element, _context);
                    Assert.That(mesh.Element.Vertices, Is.EquivalentTo(mesh.Positions.Keys), _context);
                    Assert.That(mesh.Element.Polys, Is.EquivalentTo(mesh.Outlines.Select(o => o.Poly)), _context);
                    foreach (var (vertex, position) in mesh.Positions)
                        Assert.That(Vector3.Distance(vertex.Position, position), Is.LessThan(1e-3f), _context);

                    foreach (var outline in mesh.Outlines)
                    {
                        var sides = outline.Poly.Vertices.Select((v, i) =>
                            (v, outline.Poly.Vertices[(i + 1) % outline.Poly.Vertices.Count]));
                        Assert.That(sides, Is.EquivalentTo(outline.Sides), _context);
                    }
                }

                // An Edge that joins the same Vertices as before is still the same object.
                foreach (var (ends, edge) in GetEdges())
                    if (before.TryGetValue(ends, out var old)) Assert.That(edge, Is.SameAs(old), _context);

                foreach (var pin in _pins.Where(pin => !pin.IsDisposed))
                {
                    Assert.That(pin.Edge.IsDisposed, Is.False, _context);
                    var position = Vector3.Lerp(pin.Edge.From.Position, pin.Edge.To.Position, pin.Rate);
                    Assert.That(Vector3.Distance(pin.Transform.Position, position), Is.LessThan(1e-3f), _context);
                }
            }

            private Dictionary<(Vertex, Vertex), Edge> GetEdges()
            {
                var edges = new Dictionary<(Vertex, Vertex), Edge>();
                foreach (var edge in _meshes.SelectMany(mesh => mesh.Element.Edges))
                {
                    edges.Add((edge.From, edge.To), edge);
                    edges.Add((edge.To, edge.From), edge);
                }

                return edges;
            }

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
            public List<Outline> Outlines { get; } = new();
            public Dictionary<Vertex, Vector3> Positions { get; set; } = new();
            public HashSet<(Vertex From, Vertex To)> Sides => Outlines.SelectMany(outline => outline.Sides).ToHashSet();


            public List<Vertex> GetNeighbors(Vertex vertex) => Sides
                .Where(side => side.From == vertex || side.To == vertex)
                .Select(side => side.From == vertex ? side.To : side.From).Distinct().ToList();

            // A Vertex goes with the last outline that used it.
            public void Forget()
            {
                var used = Outlines.SelectMany(outline => outline.Vertices).ToHashSet();
                foreach (var vertex in Positions.Keys.Where(vertex => !used.Contains(vertex)).ToList())
                    Positions.Remove(vertex);
            }
        }

        private class Outline
        {
            public Poly Poly { get; set; }
            public List<Vertex> Vertices { get; set; }
            public IEnumerable<(Vertex From, Vertex To)> Sides =>
                Vertices.Select((vertex, i) => (vertex, Vertices[(i + 1) % Vertices.Count]));


            public void Replace(Vertex from, Vertex to) =>
                Vertices = Vertices.Select(vertex => vertex == from ? to : vertex).ToList();

            public void Insert(Vertex start, Vertex end, Vertex added)
            {
                for (int i = 0; i < Vertices.Count; i++)
                {
                    var (from, to) = (Vertices[i], Vertices[(i + 1) % Vertices.Count]);
                    if (!(from == start && to == end) && !(from == end && to == start)) continue;
                    Vertices.Insert(i + 1, added);
                    return;
                }
            }
        }
    }
}
