using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A part of the ground, divided into triangles that go clockwise when they are seen from above. A hatching lies
    /// on the pavement.
    /// </summary>
    public class DesignFace
    {
        // Front
        public RoadMaterial Material { get; }
        public IReadOnlyList<DesignPoint> Points { get; }
        /// <summary>
        /// The corners of each triangle, as numbers of the Points.
        /// </summary>
        public IReadOnlyList<(int A, int B, int C)> Triangles { get; }


        // Content
        private DesignFace(
            RoadMaterial material, IReadOnlyList<DesignPoint> points, IReadOnlyList<(int, int, int)> triangles) =>
            (Material, Points, Triangles) = (material, points, triangles);

        // Between two ways that go beside each other and have as many points.
        internal static DesignFace CreateBetween(
            RoadMaterial material, IReadOnlyList<DesignPoint> left, IReadOnlyList<DesignPoint> right)
        {
            var points = left.Concat(right).ToArray();
            var triangles = new List<(int, int, int)>();

            for (int i = 0; i < left.Count - 1; i++)
            {
                var (from, to) = (left.Count + i, left.Count + i + 1);
                triangles.Add((i, i + 1, to));
                triangles.Add((i, to, from));
            }

            return new DesignFace(material, points, triangles);
        }

        internal static DesignFace CreatePavement(IEnumerable<Vector2> left, IEnumerable<Vector2> right) =>
            CreateBetween(
                RoadMaterial.Pavement, left.Select(CreatePoint).ToArray(), right.Select(CreatePoint).ToArray());

        // What lies inside of a border that goes around counterclockwise. A border that crosses itself has no inside.
        internal static DesignFace CreatePavement(IEnumerable<Vector2> border)
        {
            var points = border.Reverse().Select(CreatePoint).ToArray();
            using var model = new Model();
            var element = model.CreateElement();
            var vertices = points
                .Select(point => element.CreateVertex(new Vector3(point.Position.X, 0f, point.Position.Y))).ToArray();
            if (!element.TryCreateFaces(vertices, out var faces)) return null;

            var numbers = vertices.Select((vertex, i) => (vertex, i)).ToDictionary(each => each.vertex, each => each.i);
            return new DesignFace(RoadMaterial.Pavement, points, faces.Select(face =>
                (numbers[face.Vertices[0]], numbers[face.Vertices[1]], numbers[face.Vertices[2]])).ToArray());
        }

        private static DesignPoint CreatePoint(Vector2 position) => new(position, position);
    }
}
