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
        // A wall of unit squares in the XY plane that faces -Z.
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
                        element.CreatePoly(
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
                element.CreatePoly(v[0], v[2], v[3], v[1]);
                element.CreatePoly(v[5], v[7], v[6], v[4]);
                element.CreatePoly(v[4], v[6], v[2], v[0]);
                element.CreatePoly(v[1], v[3], v[7], v[5]);
                element.CreatePoly(v[2], v[6], v[7], v[3]);
                element.CreatePoly(v[4], v[0], v[1], v[5]);
            }
        }

        public static Edge GetEdge(Vertex from, Vertex to)
        {
            Assert.That(from.TryGetEdge(to, out var edge), Is.True);
            return edge;
        }

        // Everything that can be seen of an Element, to tell whether an edit changed anything.
        public static string Describe(Element element)
        {
            var vertices = element.Vertices.Select(vertex => $"{Id(vertex)}:{vertex.Position}");
            var edges = element.Edges.Select(edge => $"{Id(edge)}:{Id(edge.From)}-{Id(edge.To)}:"
                + $"{string.Join(",", edge.Polys.Select(Id))}:{edge.IsSmooth}");
            var polys = element.Polys.Select(poly => $"{Id(poly)}:{string.Join(",", poly.Vertices.Select(Id))}:"
                + $"{string.Join(",", poly.Edges.Select(Id))}:{string.Join(",", poly.UVs)}:{poly.Material}");

            return string.Join("\n", vertices.Concat(edges).Concat(polys));

            static int Id(MeshPart part) => RuntimeHelpers.GetHashCode(part);
        }

        public static List<MeshChange> Record(MeshObject source)
        {
            var changes = new List<MeshChange>();
            source.EventHub.Updated += changes.Add;
            return changes;
        }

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
            CheckList(element.Vertices);
            CheckList(element.Edges);
            CheckList(element.Polys);

            foreach (var poly in element.Polys)
            {
                var count = poly.Vertices.Count;
                Check(count >= 3 && poly.Vertices.Distinct().Count() == count, "a Poly has three different Vertices");
                Check(poly.Edges.Count == count && poly.UVs.Count == count, "a Poly has as many Edges and UVs");

                for (int i = 0; i < count; i++)
                {
                    var (from, to, edge) = (poly.Vertices[i], poly.Vertices[(i + 1) % count], poly.Edges[i]);
                    Check(from.Element == element && edge.Element == element, "a Poly uses parts of its Element");
                    Check((edge.From == from && edge.To == to) || (edge.From == to && edge.To == from),
                        "an Edge joins the Vertices of its Poly");
                    Check((edge.From == from ? edge.Forward : edge.Backward) == poly, "an Edge knows its Polys");
                }
            }

            foreach (var edge in element.Edges)
            {
                Check(edge.Polys.Count > 0, "every Edge is used");
                Check(edge.Polys.All(poly => !poly.IsDisposed && poly.Edges.Contains(edge)), "its Polys use the Edge");
                Check(edge.From.Edges.Contains(edge) && edge.To.Edges.Contains(edge), "both ends know the Edge");
            }

            foreach (var vertex in element.Vertices)
            {
                var others = vertex.Edges.Select(edge => edge.GetOther(vertex)).ToArray();
                Check(others.Length > 0, "every Vertex is used");
                Check(others.Distinct().Count() == others.Length, "one Edge joins two Vertices");
                Check(vertex.Edges.All(edge => !edge.IsDisposed && edge.Element == element), "its Edges are listed");
            }

            void CheckList(IReadOnlyList<MeshPart> parts)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    Check(parts[i].Index == i && parts[i].Element == element, "a part knows its place");
                    Check(!parts[i].IsDisposed && !parts[i].IsMarked, "no disposed or unfinished part is listed");
                }
            }

            void Check(bool condition, string rule) => Assert.That(condition, Is.True, $"{context}: {rule}");
        }
    }
}
