using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.Benchmarks
{
    /// <summary>
    /// The plan of a street grid with Tracers at random places. Every subject builds the same one in its own way.
    /// </summary>
    internal class GridNetwork
    {
        // Front
        public IReadOnlyList<Vector2> Nodes { get; }
        public IReadOnlyList<(int From, int To)> Segments { get; }
        public IReadOnlyList<(int Segment, float Distance)> Tracers { get; }

        // Internal
        private const float Spacing = 10f;
        private const double NodesPerTracer = 1.6;


        // Content
        public GridNetwork(int tracers)
        {
            var side = (int)Math.Round(Math.Sqrt(tracers * NodesPerTracer));
            Nodes = Enumerable.Range(0, side * side)
                .Select(i => new Vector2(i % side * Spacing, i / side * Spacing)).ToArray();

            var segments = new List<(int, int)>();
            for (int i = 0; i < Nodes.Count; i++)
            {
                if (i % side + 1 < side) segments.Add((i, i + 1));
                if (i / side + 1 < side) segments.Add((i, i + side));
            }
            Segments = segments;

            // The same seed gives the same places on .NET and on Mono.
            var random = new Random(1);
            Tracers = Enumerable.Range(0, tracers)
                .Select(_ => (random.Next(segments.Count), (float)random.NextDouble() * Spacing)).ToArray();
        }
    }
}
