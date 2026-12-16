using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.Mep
{
    public partial class Element
    {
        // Content --------------------
        // Collision
        /// <summary>
        /// Finds where Faces of this Element pass through Faces of another one. What only touches or lies in the same
        /// plane is left out.
        /// </summary>
        public IReadOnlyList<FaceCollision> FindCollisions(Element other)
        {
            ThrowIfDisposed();
            if (other == null) throw new ArgumentNullException(nameof(other));
            other.ThrowIfDisposed();
            if (other.Model != Model) throw new ArgumentException("The Elements must share a Model.", nameof(other));

            return Model.FindCollisions(_polys.SelectMany(poly => poly.Faces), face => face.Element == other);
        }

        // Weld
        /// <summary>
        /// Welds every Vertex of this Element. See the other overload.
        /// </summary>
        public int Weld(float radius) => Weld(_polys.SelectMany(poly => poly.Vertices).ToArray(), radius);

        /// <summary>
        /// Merges the given Vertices that are no farther apart than the radius, and returns how many are gone. The one
        /// that comes first stays and keeps its position. A Face that uses two of them is removed. Vertices stay apart
        /// when an Edge would get more than two Faces, or two on the same side.
        /// </summary>
        public int Weld(IReadOnlyList<Vertex> vertices, float radius)
        {
            if (vertices == null) throw new ArgumentNullException(nameof(vertices));
            if (!(radius >= 0f) || float.IsInfinity(radius)) throw new ArgumentOutOfRangeException(nameof(radius));

            using (Edit())
            {
                foreach (var vertex in vertices) ValidatePart(vertex, nameof(vertices));
                var members = vertices.Distinct().ToArray();
                var places = Enumerable.Range(0, members.Length).ToDictionary(i => members[i]);
                var (count, welded, rest) = (0, 0, 0);

                // What did not fit can fit once something else is welded.
                do
                {
                    (welded, rest) = (0, 0);
                    foreach (var vertex in members)
                        if (!vertex.IsDisposed) WeldAround(vertex);
                    count += welded;
                }
                while (welded > 0 && rest > 0);

                return count;

                void WeldAround(Vertex vertex)
                {
                    var others = Model.FindVertices(vertex.Position, radius)
                        .Where(other => places.TryGetValue(other, out var place) && place > places[vertex])
                        .OrderBy(other => places[other]).ToArray();

                    foreach (var other in others)
                    {
                        if (TryWeld(vertex, other)) welded++;
                        else rest++;
                    }
                }
            }
        }

        private bool TryWeld(Vertex vertex, Vertex other)
        {
            var gone = other.Faces.Where(face => face.IndexOf(vertex) >= 0).ToArray();
            if (FindFault(new Dictionary<Vertex, Vertex> { [other] = vertex }, gone) != null) return false;

            foreach (var face in gone) RemoveFace(face);
            Join(vertex.Poly, other.Poly);
            Absorb(vertex, other);

            // Whoever follows something that is replaced has to know before that is replaced again.
            RepairSegments();
            TellReports();

            return true;
        }
    }
}
