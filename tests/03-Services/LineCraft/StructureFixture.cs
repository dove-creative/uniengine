using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    internal static class StructureFixture
    {
        // Lines --------------------
        public static Axis CreateAxis(Vector3 from, Vector3 to) => new(new LinearSegment(new Node(from), new Node(to)));

        // A route through new Nodes, with a straight segment between each two of them.
        public static Axis CreateAxis(params Vector3[] points) =>
            CreateAxis(points.Select(point => new Node(point)).ToArray());

        public static Axis CreateAxis(params Node[] nodes)
        {
            var route = new Route<Vector3, Quaternion>();
            for (int i = 1; i < nodes.Length; i++)
                route.Append(new SegmentView(new LinearSegment(nodes[i - 1], nodes[i]), true));

            return new Axis(route);
        }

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
                        $"{vertex.Position:R} {face.Edges[i].IsSmooth} {face.Edges[i].Segment != null}")
                    .ToArray();
                var first = Enumerable.Range(0, 3).OrderBy(i => corners[i], System.StringComparer.Ordinal).First();
                var rotated = Enumerable.Range(0, 3).Select(i => corners[(first + i) % 3]);

                return $"{face.Material}: {string.Join(", ", rotated)}";
            })
            .OrderBy(line => line, System.StringComparer.Ordinal).ToArray();

        public static void CheckNear(Vector3 actual, Vector3 expected, float tolerance = 1e-4f) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance), $"{actual} is not {expected}");

        public static IEnumerable<float> GetMarks(Axis axis) =>
            axis.Points.Where(point => point.IsMark).Select(point => point.Distance);
    }
}
