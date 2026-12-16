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

        // Internal
        private const float Width = 0.12f;
        private const float Depth = 0.1f;
        private const int Rails = 4;
        private readonly Poly _window;
        // Where the bars meet at a Vertex of the window: outside on the wall and in front, then inside in front
        // and on the wall.
        private readonly Dictionary<Vertex, Vertex[]> _corners = new();


        // Content --------------------
        // Construction
        public WindowFrame(Poly window)
        {
            _window = window;
            Element = window.Element.Model.CreateElement();

            using (Element.Edit())
            {
                foreach (var vertex in window.Vertices)
                {
                    _corners.Add(vertex, Enumerable.Range(0, Rails)
                        .Select(_ => Element.CreateVertex(vertex.Position)).ToArray());
                }

                for (int i = 0; i < window.Vertices.Count; i++)
                {
                    var from = _corners[window.Vertices[i]];
                    var to = _corners[window.Vertices[(i + 1) % window.Vertices.Count]];

                    for (int j = 0; j < Rails - 1; j++)
                        Element.CreatePoly(from[j], to[j], to[j + 1], from[j + 1]).Material = Material;
                }

                Place();
            }

            Follow();
        }

        public WindowFrame(Poly window, FrameData data)
        {
            _window = window;
            Element = window.Element.Model.CreateElement(data.Element);

            foreach (var (vertex, corner) in window.Vertices.Zip(data.Corners))
                _corners.Add(vertex, corner.Select(index => Element.Vertices[index]).ToArray());

            Follow();
        }

        public FrameData Save() => new(
            Element.Save(),
            _window.Vertices.Select(vertex => _corners[vertex].Select(each => each.Index).ToArray()).ToArray());

        // The front outer Edge of the bar along an Edge of the window.
        public Edge GetRail(Edge edge) => GetRail(_corners[edge.From], _corners[edge.To], 1);

        // Window
        private void Follow()
        {
            _window.EventHub.Connect(this).OnUpdated(Place).OnDisposing(Dispose);
            foreach (var edge in _window.Edges) Follow(edge);
        }

        private void Follow(Edge edge) => edge.EventHub.Connect(this).OnUpdated(change =>
        {
            if (change.Type == MeshEvents.Split) SplitBar(edge, (Edge)change.Other);
            if (change.Type == MeshEvents.Merge && !edge.IsDisposed) MergeBars((Edge)change.Other);
        });

        private void Place()
        {
            var positions = _window.Vertices.Select(vertex => vertex.Position).ToArray();
            var (count, normal) = (positions.Length, _window.Normal);

            using (Element.Edit())
            {
                for (int i = 0; i < count; i++)
                {
                    var before = Vector3.Normalize(positions[i] - positions[(i + count - 1) % count]);
                    var after = Vector3.Normalize(positions[(i + 1) % count] - positions[i]);
                    var (first, second) = (Vector3.Cross(normal, before), Vector3.Cross(normal, after));

                    // Keeps both bars equally wide where they meet. A very sharp corner is cut short.
                    var inward = (first + second) * (Width / MathF.Max(1f + Vector3.Dot(first, second), 0.2f));
                    var corner = _corners[_window.Vertices[i]];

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
            var (from, to) = (_corners[edge.From], _corners[added.To]);
            var middle = new Vertex[Rails];

            using (Element.Edit())
            {
                for (int i = 0; i < Rails; i++)
                {
                    // What is attached to a rail keeps its place only when the rail is split where the window was.
                    var rail = GetRail(from, to, i);
                    rail.Split(Math.Clamp(rail.GetRate(edge.To.Position), 0.01f, 0.99f));
                    middle[i] = rail.To;
                }

                for (int i = 0; i < Rails - 1; i++)
                {
                    var side = middle[i].Polys.Single(poly => poly.Vertices.Contains(middle[i + 1]));
                    side.Split(middle[i], middle[i + 1]);
                }

                _corners.Add(edge.To, middle);
                Place();
            }

            Follow(added);
        }

        private void MergeBars(Edge removed)
        {
            _corners.Remove(removed.From.IsDisposed ? removed.From : removed.To, out var corner);

            using (Element.Edit())
            {
                for (int i = 0; i < Rails - 1; i++)
                {
                    var sides = GetRail(corner, corner, i, i + 1).Polys;
                    sides[0].Merge(sides[1]);
                }

                foreach (var vertex in corner) vertex.Edges[0].Merge(vertex.Edges[1]);
                Place();
            }
        }

        private static Edge GetRail(Vertex[] from, Vertex[] to, int index) => GetRail(from, to, index, index);
        private static Edge GetRail(Vertex[] from, Vertex[] to, int fromIndex, int toIndex) =>
            from[fromIndex].TryGetEdge(to[toIndex], out var rail)
                ? rail
                : throw new InvalidOperationException("The frame has no bar there.");

        public void Dispose() => Element.Dispose();
    }
}
