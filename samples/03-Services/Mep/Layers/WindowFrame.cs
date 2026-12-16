using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniEngine.Samples.Mep
{
    internal record FrameData(ElementData Element, int[][] Corners);

    // A bar along each Edge of the window. Only the bar whose Edge was split or merged is changed.
    internal class WindowFrame : IDisposable
    {
        // Front
        public const int Material = 2;
        public Element Element { get; }
        // Whether every bar still has a length inside, where the bars beside it take some of it away.
        public bool HasRoom => GetBars().All(bar => Vector3.Dot(
            bar.To[2].Position - bar.From[2].Position, bar.To[1].Position - bar.From[1].Position) > 0f);

        // Internal
        private const float Width = 0.12f;
        private const float Depth = 0.1f;
        private const int Rails = 4;
        private readonly IReadOnlyList<Segment> _sides;
        // Where the bars meet at a Vertex of the window: outside on the wall and in front, then inside in front
        // and on the wall.
        private readonly Dictionary<Vertex, Vertex[]> _corners = new();


        // Content --------------------
        // Construction
        public WindowFrame(IReadOnlyList<Segment> sides)
        {
            _sides = sides;
            Element = sides[0].Element.Model.CreateElement();

            using (Element.Edit())
            {
                foreach (var vertex in GetOutline())
                {
                    _corners.Add(vertex, Enumerable.Range(0, Rails)
                        .Select(_ => Element.CreateVertex(vertex.Position)).ToArray());
                }

                Place();
                foreach (var (from, to) in GetBars().ToArray()) FillBar(from, to);

                // A rail is one line along the whole side, like the side of the window it follows.
                foreach (var side in sides)
                    for (int i = 0; i < Rails; i++)
                        Element.CreateSegment(side.Vertices.Select(vertex => _corners[vertex][i]).ToArray());
            }

            Follow();
        }

        public WindowFrame(IReadOnlyList<Segment> sides, FrameData data)
        {
            _sides = sides;
            Element = sides[0].Element.Model.CreateElement(data.Element);

            foreach (var (vertex, corner) in GetOutline().Zip(data.Corners))
                _corners.Add(vertex, corner.Select(index => Element.Polys[0].Vertices[index]).ToArray());

            Follow();
        }

        public FrameData Save() => new(
            Element.Save(),
            GetOutline().Select(vertex => _corners[vertex].Select(each => each.Index).ToArray()).ToArray());

        // The front outer Edge of the bar along an Edge of the window.
        public Edge GetRail(Edge edge) => GetRail(_corners[edge.From], _corners[edge.To], 1);

        // Window
        private void Follow()
        {
            foreach (var side in _sides)
            {
                side.EventHub.Connect(this).OnUpdated(Place).OnDisposing(Dispose);
                foreach (var edge in side.Edges) Follow(edge);
            }
        }

        private void Follow(Edge edge) => edge.EventHub.Connect(this).OnUpdated(change =>
        {
            if (change.Type == MeshEvents.Split) SplitBar(edge, (Edge)change.Other);
            if (change.Type == MeshEvents.Merge && !edge.IsDisposed) MergeBars();
        });

        private Vertex[] GetOutline() => _sides.SelectMany(side => side.Vertices.SkipLast(1)).ToArray();

        private IEnumerable<(Vertex[] From, Vertex[] To)> GetBars()
        {
            var corners = GetOutline().Select(vertex => _corners[vertex]).ToArray();
            return corners.Select((corner, i) => (corner, corners[(i + 1) % corners.Length]));
        }

        private void Place()
        {
            var outline = GetOutline();
            var positions = outline.Select(vertex => vertex.Position).ToArray();
            var (count, normal) = (positions.Length, _sides[0].Edges[0].Normal);

            using (Element.Edit())
            {
                for (int i = 0; i < count; i++)
                {
                    var before = Vector3.Normalize(positions[i] - positions[(i + count - 1) % count]);
                    var after = Vector3.Normalize(positions[(i + 1) % count] - positions[i]);
                    var (first, second) = (Vector3.Cross(normal, before), Vector3.Cross(normal, after));

                    // Keeps both bars equally wide where they meet. A very sharp corner is cut short.
                    var inward = (first + second) * (Width / MathF.Max(1f + Vector3.Dot(first, second), 0.2f));
                    var corner = _corners[outline[i]];

                    corner[0].Position = positions[i];
                    corner[1].Position = positions[i] + normal * Depth;
                    corner[2].Position = positions[i] + normal * Depth + inward;
                    corner[3].Position = positions[i] + inward;
                }
            }
        }

        // Bars
        private void SplitBar(Edge edge, Edge added)
        {
            var point = edge.To;
            var vertices = edge.Segment.Vertices.ToList();
            var index = vertices.IndexOf(point);
            var (from, to) = (_corners[vertices[index - 1]], _corners[vertices[index + 1]]);

            using (Element.Edit())
            {
                var middle = Enumerable.Range(0, Rails).Select(i => SplitRail(GetRail(from, to, i))).ToArray();
                _corners.Add(point, middle);

                // The Faces still reach over the new corner, so both halves are filled again.
                var corners = from.Concat(middle).Concat(to).ToArray();
                foreach (var face in middle.SelectMany(vertex => vertex.Faces).Distinct().ToArray()) face.Dispose();
                foreach (var face in from.SelectMany(vertex => vertex.Faces).Distinct().ToArray())
                    if (face.Vertices.All(corners.Contains)) face.Dispose();
                FillBar(from, middle);
                FillBar(middle, to);
                Place();
            }

            Follow(added);

            // What is attached to a rail keeps its place only when the rail is split where the window was.
            Vertex SplitRail(Edge rail)
            {
                rail.Split(Math.Clamp(rail.GetRate(point.Position), 0.01f, 0.99f));
                return rail.To;
            }
        }

        private void MergeBars()
        {
            _corners.Remove(_corners.Keys.Single(vertex => vertex.IsDisposed), out var corner);

            using (Element.Edit())
            {
                foreach (var vertex in corner)
                {
                    var rails = vertex.Edges.Where(edge => edge.Segment != null).ToArray();
                    rails[0].Merge(rails[1]);
                }

                Place();
            }
        }

        // A bar without room is filled as well. HasRoom tells about it afterwards.
        private void FillBar(Vertex[] from, Vertex[] to)
        {
            for (int i = 0; i < Rails - 1; i++)
            {
                var face = Element.CreateFace(from[i], to[i], to[i + 1]);
                var other = Element.CreateFace(from[i], to[i + 1], from[i + 1]);
                (face.Material, other.Material) = (Material, Material);
                face.Edges[2].IsSmooth = true;
            }
        }

        private static Edge GetRail(Vertex[] from, Vertex[] to, int index) =>
            from[index].TryGetEdge(to[index], out var rail)
                ? rail
                : throw new InvalidOperationException("The frame has no bar there.");

        public void Dispose() => Element.Dispose();
    }
}
