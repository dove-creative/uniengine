using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// What a bar looks like when it is cut straight through. X points to the outside of the structure and Y upward on
    /// a bar along the first axis. Bars along the other axes have the same section, turned into their direction.
    /// </summary>
    public class Section
    {
        // Front
        /// <summary>
        /// The corners in counterclockwise order. The axis runs through (0, 0).
        /// </summary>
        public IReadOnlyList<Vector2> Outline { get; }

        // Internal
        internal IReadOnlyList<(int A, int B, int C)> Triangles { get; }


        // Content --------------------
        // Construction
        /// <summary>
        /// Takes the corners in either order. The outline can be concave, but it must not cross itself.
        /// </summary>
        public Section(params Vector2[] outline)
        {
            if (outline == null) throw new ArgumentNullException(nameof(outline));
            if (outline.Length < 3)
                throw new ArgumentException("A section needs three corners.", nameof(outline));
            if (!outline.All(UniMath.IsFinite)) throw new ArgumentOutOfRangeException(nameof(outline));

            var area = outline.Select((point, i) => GetCross(point, outline[(i + 1) % outline.Length])).Sum();
            Outline = Array.AsReadOnly(area < 0d ? outline.Reverse().ToArray() : outline.ToArray());
            Triangles = Triangulate();

            double GetCross(Vector2 a, Vector2 b) => (double)a.X * b.Y - (double)a.Y * b.X;
        }

        /// <summary>
        /// A rectangle around the axis. The depth goes from the inside to the outside.
        /// </summary>
        public static Section Rectangle(float depth, float width)
        {
            if (!(depth > 0f) || float.IsInfinity(depth)) throw new ArgumentOutOfRangeException(nameof(depth));
            if (!(width > 0f) || float.IsInfinity(width)) throw new ArgumentOutOfRangeException(nameof(width));

            var half = new Vector2(depth, width) / 2f;
            return new Section(-half, new Vector2(half.X, -half.Y), half, new Vector2(-half.X, half.Y));
        }

        // Every end of every bar is filled in the same way, so it is worked out once.
        private (int A, int B, int C)[] Triangulate()
        {
            var element = new Model().CreateElement();
            var vertices = Outline.Select(point => element.CreateVertex(new Vector3(point, 0f))).ToArray();
            if (!element.TryCreateFaces(vertices, out var faces))
                throw new ArgumentException("The outline crosses itself or has no area.", nameof(Outline));

            return faces.Select(face => (
                Array.IndexOf(vertices, face.Vertices[0]),
                Array.IndexOf(vertices, face.Vertices[1]),
                Array.IndexOf(vertices, face.Vertices[2]))).ToArray();
        }

        // Query
        // How far the section reaches into the negative and positive direction.
        internal (float Min, float Max) GetRange(Vector2 direction)
        {
            var distances = Outline.Select(point => Vector2.Dot(point, direction)).ToArray();
            return (distances.Min(), distances.Max());
        }
    }
}
