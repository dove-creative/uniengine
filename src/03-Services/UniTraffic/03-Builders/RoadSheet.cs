using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    // A Design as it is painted among its neighbors. Of its outer lines only that is left which still lies at the edge
    // of all of them together.
    internal class RoadSheet
    {
        // Front
        public Design Design { get; }
        public IReadOnlyCollection<Design> Neighbors => _neighbors;
        // Everything that lies on the pavement.
        public IReadOnlyList<RoadFace> Faces => _faces ??= CreateFaces();

        // Internal
        private HashSet<Design> _neighbors;
        // The outer lines, with the distances along them.
        private (DesignLine Line, float From, float To)[] _outer;
        private IReadOnlyList<RoadFace> _faces;


        // Content --------------------
        public RoadSheet(Design design, IReadOnlyCollection<Design> neighbors)
        {
            (Design, _neighbors) = (design, neighbors.ToHashSet());
            _outer = FindOuterLines().ToArray();
        }

        // Tells it which neighbors it has now. Returns whether that makes a difference here, which is also so when one
        // that has stayed is no neighbor any more. Where others come or go, everything is built again anyway.
        public bool Place(IReadOnlyCollection<Design> neighbors, HashSet<Design> stayed)
        {
            if (_neighbors.SetEquals(neighbors)) return false;
            var hasOthers = !_neighbors.Where(stayed.Contains).ToHashSet().SetEquals(neighbors.Where(stayed.Contains));
            _neighbors = neighbors.ToHashSet();

            var outer = FindOuterLines().ToArray();
            var isChanged = !outer.SequenceEqual(_outer);
            if (isChanged) (_outer, _faces) = (outer, null);
            return isChanged || hasOthers;
        }

        private IEnumerable<(DesignLine Line, float From, float To)> FindOuterLines()
        {
            var lines = Design.Lines.Where(line => line.IsOuter).ToDictionary(line => (object)line.Path.Segment);
            var areas = _neighbors.SelectMany(neighbor => neighbor.Areas).ToArray();

            foreach (var edge in Design.Areas.SelectMany(area => area.FindFreeEdges(areas)))
                if (lines.TryGetValue(edge.Segment, out var line)) yield return (line, edge.From, edge.To);
        }

        private RoadFace[] CreateFaces() => Design.Hatchings.Select(RoadFace.Create)
            .Concat(Design.Lines.Where(line => !line.IsOuter)
                .Select(line => RoadFace.Create(line, 0f, line.Path.Segment.Length)))
            .Concat(_outer.Select(part => RoadFace.Create(part.Line, part.From, part.To))).ToArray();
    }
}
