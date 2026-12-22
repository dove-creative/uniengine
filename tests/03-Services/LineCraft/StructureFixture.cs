using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using Segment = BlackThunder.GeoSystem.Geometry.Solid.Segment;

namespace BlackThunder.UniEngine.Tests
{
    internal static class StructureFixture
    {
        // Lines --------------------
        public static Line CreateLine(Vector3 from, Vector3 to, Line parent = null) =>
            new(new Segment(new Node(from), new Node(to)), parent);

        // A route through new Nodes, with a straight segment between each two of them.
        public static Line CreateLine(params Vector3[] points) =>
            CreateLine(points.Select(point => new Node(point)).ToArray());

        public static Line CreateLine(params Node[] nodes)
        {
            if (nodes.Length == 2) return new Line(new Segment(nodes[0], nodes[1]));

            var route = new Route<Vector3, Quaternion>();
            for (int i = 1; i < nodes.Length; i++)
                route.Append(new SegmentView(new Segment(nodes[i - 1], nodes[i]), true));

            return new Line(route);
        }

        public static Line AddPoints(this Line line, params float[] distances)
        {
            foreach (var distance in distances) line.AddPoint(new Location(distance));
            return line;
        }

        public static float[] GetDistances(Line line) => line.Points.Select(point => point.Distance).ToArray();

        // Rules --------------------
        // A Rule that is written where it is used.
        public class CodeRule : Rule
        {
            private readonly Action<Blueprint> _build;

            public CodeRule(Action<Blueprint> build) => _build = build;

            protected internal override void Build(Blueprint blueprint) => _build(blueprint);
        }

        // The bars of a GridRule along one of its lines.
        public static Shape[] GetBars(this Structure structure, Line axis) => structure.Blueprint.Children
            .Where(child => child.BaseLines[0].Parent == axis).SelectMany(child => child.Shapes).ToArray();

        // The bars of a Blueprint and of all those below it.
        public static Shape[] GetAllBars(Blueprint blueprint) =>
            blueprint.Shapes.Concat(blueprint.Children.SelectMany(GetAllBars)).ToArray();

        public static Element[] GetMeshes(this Structure structure, Line axis) =>
            structure.GetBars(axis).Select(bar => bar.Element).ToArray();

        // Meshes --------------------
        public static Vertex[] GetVertices(Element element) =>
            element.Polys.SelectMany(poly => poly.Vertices).ToArray();

        public static Face[] GetFaces(Element element) => element.Polys.SelectMany(poly => poly.Faces).ToArray();

        // The sum of the pyramids between a point and each Face, which is positive when the Faces point outward.
        public static float GetVolume(Element element)
        {
            var origin = GetVertices(element)[0].Position;
            return GetFaces(element).Sum(face => Vector3.Dot(
                face.Vertices[0].Position - origin,
                Vector3.Cross(face.Vertices[1].Position - origin, face.Vertices[2].Position - origin))) / 6f;
        }

        public static (Vector3 Min, Vector3 Max) GetBounds(Element element)
        {
            var positions = GetVertices(element).Select(vertex => vertex.Position).ToArray();
            return (positions.Aggregate(Vector3.Min), positions.Aggregate(Vector3.Max));
        }

        // Every Edge between two Faces makes a solid without an opening.
        public static void CheckSolid(Element element)
        {
            Assert.That(GetFaces(element), Is.Not.Empty);
            Assert.That(element.Polys.SelectMany(poly => poly.Edges).Where(edge => edge.IsBorder), Is.Empty);
        }

        // What there is to see of a mesh, regardless of the order of its parts.
        public static string[] Describe(Element element) => GetFaces(element)
            .Select(face =>
            {
                var corners = face.Vertices
                    .Select((vertex, i) =>
                        $"{vertex.Position:R} {face.UVs[i]:R} {face.Edges[i].IsSmooth} {face.Edges[i].Segment != null}")
                    .ToArray();
                var first = Enumerable.Range(0, 3).OrderBy(i => corners[i], StringComparer.Ordinal).First();
                var rotated = Enumerable.Range(0, 3).Select(i => corners[(first + i) % 3]);

                return $"{face.Material}: {string.Join(", ", rotated)}";
            })
            .OrderBy(line => line, StringComparer.Ordinal).ToArray();

        public static void CheckNear(Vector3 actual, Vector3 expected, float tolerance = 1e-4f) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance), $"{actual} is not {expected}");

        // However the bars got to their state, they look like those of a structure that is made there.
        public static void CheckLikeNew(Structure structure, Structure expected)
        {
            var (meshes, others) = (Sort(structure), Sort(expected));
            Assert.That(meshes.Length, Is.EqualTo(others.Length));
            Assert.That(DescribeProps(structure), Is.EqualTo(DescribeProps(expected)));

            foreach (var (mesh, other) in meshes.Zip(others))
            {
                Assert.That(Describe(mesh), Is.EqualTo(Describe(other)));
                Assert.That(CountParts(mesh), Is.EqualTo(CountParts(other)));
            }

            static Element[] Sort(Structure structure) => structure.Model.Elements
                .OrderBy(element => string.Join("|", Describe(element)), StringComparer.Ordinal).ToArray();

            static string[] DescribeProps(Structure structure) => structure.Props
                .Select(prop => $"{prop.ModelPath} {prop.Position:R} {prop.Rotation}")
                .OrderBy(line => line, StringComparer.Ordinal).ToArray();

            static (int Polys, int Vertices, int Segments) CountParts(Element mesh) =>
                (mesh.Polys.Count, GetVertices(mesh).Length, mesh.Polys.Sum(poly => poly.Segments.Count));
        }
    }
}
