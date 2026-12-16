using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    internal static class MeshFixture
    {
        // A wall of unit squares in the XY plane that faces -Z. Square i has the Faces i * 2 and i * 2 + 1.
        public static Vertex[,] CreateGrid(Element element, int columns, int rows)
        {
            var vertices = new Vertex[columns + 1, rows + 1];

            using (element.Edit())
            {
                for (int y = 0; y <= rows; y++)
                    for (int x = 0; x <= columns; x++)
                        vertices[x, y] = element.CreateVertex(new Vector3(x, y, 0f));

                for (int y = 0; y < rows; y++)
                {
                    for (int x = 0; x < columns; x++)
                    {
                        element.CreateFaces(
                            vertices[x, y], vertices[x, y + 1], vertices[x + 1, y + 1], vertices[x + 1, y]);
                    }
                }
            }

            return vertices;
        }

        // A closed unit cube that faces outward.
        public static void CreateCube(Element element)
        {
            using (element.Edit())
            {
                var v = Enumerable.Range(0, 8)
                    .Select(i => element.CreateVertex(new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1))).ToArray();
                element.CreateFaces(v[0], v[2], v[3], v[1]);
                element.CreateFaces(v[5], v[7], v[6], v[4]);
                element.CreateFaces(v[4], v[6], v[2], v[0]);
                element.CreateFaces(v[1], v[3], v[7], v[5]);
                element.CreateFaces(v[2], v[6], v[7], v[3]);
                element.CreateFaces(v[4], v[0], v[1], v[5]);
            }
        }

        public static Face[] GetSquare(Element element, int index) =>
            element.Polys[0].Faces.Skip(index * 2).Take(2).ToArray();

        public static Vertex[] GetVertices(Element element) =>
            element.Polys.SelectMany(poly => poly.Vertices).ToArray();
        public static Edge[] GetEdges(Element element) =>
            element.Polys.SelectMany(poly => poly.Edges).ToArray();
        public static Segment[] GetSegments(Element element) =>
            element.Polys.SelectMany(poly => poly.Segments).ToArray();
        public static Face[] GetFaces(Element element) =>
            element.Polys.SelectMany(poly => poly.Faces).ToArray();

        public static (int Vertices, int Edges, int Faces) Count(Element element) =>
            (GetVertices(element).Length, GetEdges(element).Length, GetFaces(element).Length);

        public static Edge GetEdge(Vertex from, Vertex to)
        {
            Assert.That(from.TryGetEdge(to, out var edge), Is.True);
            return edge;
        }

        // Everything that can be seen of an Element, to tell whether an edit changed anything.
        public static string Describe(Element element)
        {
            return string.Join("\n", element.Polys.Select(poly => string.Join(
                "\n",
                $"{Id(poly)}",
                string.Join(" ", poly.Vertices.Select(vertex => $"{Id(vertex)}:{vertex.Position}")),
                string.Join(" ", poly.Edges.Select(edge => $"{Id(edge)}:{Ids(edge.From, edge.To)}:"
                    + $"{Id(edge.Forward)}:{Id(edge.Backward)}:{Id(edge.Segment)}:{edge.IsSmooth}")),
                string.Join(" ", poly.Segments.Select(segment =>
                    $"{Id(segment)}:{Ids(segment.Vertices.ToArray())}")),
                string.Join(" ", poly.Faces.Select(face => $"{Id(face)}:{Ids(face.Vertices.ToArray())}:"
                    + $"{Ids(face.Edges.ToArray())}:{string.Join(",", face.UVs)}:{face.Material}")))));

            static string Ids(params MeshPart[] parts) => string.Join(",", parts.Select(Id));
            static int Id(MeshPart part) => RuntimeHelpers.GetHashCode(part);
        }

        public static List<MeshChange> Record(MeshObject source)
        {
            var changes = new List<MeshChange>();
            source.EventHub.Updated += changes.Add;
            return changes;
        }

        public static void AssertChanges(IEnumerable<MeshChange> changes, params (MeshEvents, MeshObject)[] expected) =>
            Assert.That(changes.Select(change => (change.Type, change.Other)), Is.EqualTo(expected));

        public static void AssertRejected<T>(Element element, Action edit) where T : Exception
        {
            var before = Describe(element);
            var reports = 0;
            void Count(MeshChange change) => reports++;

            element.EventHub.Updated += Count;
            Assert.That(() => edit(), Throws.InstanceOf<T>());
            element.EventHub.Updated -= Count;

            Assert.That(Describe(element), Is.EqualTo(before));
            Assert.That(reports, Is.Zero);
        }

        public static void AssertSound(Element element, string context = null)
        {
            for (int i = 0; i < element.Polys.Count; i++)
            {
                var poly = element.Polys[i];
                Check(poly.Index == i && poly.Element == element, "a Poly knows its place");
                Check(!poly.IsDisposed && !poly.IsMarked, "no disposed or unfinished Poly is listed");
                CheckList(poly, poly.Vertices);
                CheckList(poly, poly.Edges);
                CheckList(poly, poly.Segments);
                CheckList(poly, poly.Faces);
                CheckAttached(poly);
                foreach (var face in poly.Faces) CheckFace(face);
                foreach (var edge in poly.Edges) CheckEdge(edge);
                foreach (var segment in poly.Segments) CheckSegment(segment);
                foreach (var vertex in poly.Vertices) CheckVertex(vertex);
            }

            void CheckList(Poly poly, IReadOnlyList<PolyPart> parts)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    Check(parts[i].Index == i && parts[i].Poly == poly, "a part knows its place");
                    Check(!parts[i].IsDisposed && !parts[i].IsMarked, "no disposed or unfinished part is listed");
                }
            }

            void CheckAttached(Poly poly)
            {
                var attached = new HashSet<Vertex>();
                var next = new Stack<Vertex>(poly.Vertices.Take(1));

                while (next.Count > 0)
                {
                    var vertex = next.Pop();
                    if (!attached.Add(vertex)) continue;
                    foreach (var other in vertex.Faces.SelectMany(face => face.Vertices)) next.Push(other);
                }

                Check(attached.Count > 0 && attached.Count == poly.Vertices.Count, "a Poly is attached to itself");
            }

            void CheckFace(Face face)
            {
                Check(face.Vertices.Count == 3 && face.Vertices.Distinct().Count() == 3, "a Face has three Vertices");
                Check(face.Edges.Count == 3 && face.UVs.Count == 3, "a Face has three Edges and UVs");

                for (int i = 0; i < 3; i++)
                {
                    var (from, to, edge) = (face.Vertices[i], face.Vertices[(i + 1) % 3], face.Edges[i]);
                    Check(from.Poly == face.Poly && edge.Poly == face.Poly, "a Face uses parts of its Poly");
                    Check((edge.From == from && edge.To == to) || (edge.From == to && edge.To == from),
                        "an Edge joins the Vertices of its Face");
                    Check((edge.From == from ? edge.Forward : edge.Backward) == face, "an Edge knows its Faces");
                }
            }

            void CheckEdge(Edge edge)
            {
                Check(edge.Faces.Count > 0, "every Edge is used");
                Check(edge.Faces.All(face => !face.IsDisposed && face.Edges.Contains(edge)), "its Faces use the Edge");
                Check(edge.From.Edges.Contains(edge) && edge.To.Edges.Contains(edge), "both ends know the Edge");
                Check(edge.Segment == null || (edge.Segment.Poly == edge.Poly && edge.Segment.Edges.Contains(edge)),
                    "an Edge is a piece of its Segment");
            }

            void CheckSegment(Segment segment)
            {
                var (edges, vertices) = (segment.Edges, segment.Vertices);
                Check(edges.Count > 0 && edges.Distinct().Count() == edges.Count, "a Segment uses an Edge once");
                Check(edges.All(edge => edge.Segment == segment), "the Edges of a Segment know it");
                Check(vertices.Count == edges.Count + 1, "a Segment has one Vertex more than Edges");
                Check(vertices[0] == segment.From && vertices[^1] == segment.To, "a Segment knows its ends");
                for (int i = 0; i < edges.Count; i++)
                    Check(edges[i].GetOther(vertices[i]) == vertices[i + 1], "a Segment has no gap");
            }

            void CheckVertex(Vertex vertex)
            {
                var others = vertex.Edges.Select(edge => edge.GetOther(vertex)).ToArray();
                Check(others.Length > 0 || vertex.Poly.Vertices.Count == 1, "a Vertex is used or alone");
                Check(others.Distinct().Count() == others.Length, "one Edge joins two Vertices");
                Check(vertex.Edges.All(edge => !edge.IsDisposed && edge.Poly == vertex.Poly), "its Edges are listed");
            }

            void Check(bool condition, string rule) => Assert.That(condition, Is.True, $"{context}: {rule}");
        }
    }
}
