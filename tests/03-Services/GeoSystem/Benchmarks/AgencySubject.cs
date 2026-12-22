using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.UniEngine.Benchmarks
{
    /// <summary>
    /// The entities of an ECS World, with any agency.
    /// </summary>
    internal class AgencySubject : Subject
    {
        // Internal
        protected GeoAgency Agency { get; }
        private TracerMove[] _moves;
        private readonly HashSet<ulong> _wanted = new() { 1, 2, 3 };
        private readonly List<ulong> _found = new();


        // Content --------------------
        // Construction
        public AgencySubject(GeoAgency agency) => Agency = agency;

        // Ids start at 1 with the Nodes, then the Segments and then the Tracers.
        public override void Build(GridNetwork network)
        {
            var links = network.Nodes.Select(_ => new List<ulong>()).ToArray();
            var firstSegment = (ulong)network.Nodes.Count + 1;
            var firstTracer = firstSegment + (ulong)network.Segments.Count;
            for (int i = 0; i < network.Segments.Count; i++)
            {
                links[network.Segments[i].From].Add(firstSegment + (ulong)i);
                links[network.Segments[i].To].Add(firstSegment + (ulong)i);
            }

            using var change = Agency.BeginChange();
            for (int i = 0; i < network.Nodes.Count; i++)
                Agency.Set((ulong)i + 1, new NodeData
                {
                    Kind = GeoKinds.PlanarNode,
                    PlanarPosition = network.Nodes[i],
                    Segments = links[i],
                });
            for (int i = 0; i < network.Segments.Count; i++)
            {
                var (from, to) = network.Segments[i];
                Agency.Set(firstSegment + (ulong)i, new SegmentData
                {
                    Kind = GeoKinds.PlanarLinearSegment,
                    From = (ulong)from + 1,
                    To = (ulong)to + 1,
                    Length = (network.Nodes[to] - network.Nodes[from]).Length(),
                });
            }
            for (int i = 0; i < network.Tracers.Count; i++)
                Agency.Set(firstTracer + (ulong)i, new TracerData
                {
                    Kind = GeoKinds.PlanarTracer,
                    Segment = firstSegment + (ulong)network.Tracers[i].Segment,
                    Location = new Location(network.Tracers[i].Distance),
                });

            _moves = Enumerable.Range(0, network.Tracers.Count)
                .Select(i => new TracerMove(firstTracer + (ulong)i, MoveDistance)).ToArray();
        }

        public override void Dispose() => Agency.Dispose();

        // Operations
        public override void Move() => Agency.MoveTracers(_moves);

        public override double Read()
        {
            var sum = 0d;
            foreach (var move in _moves)
                if (Agency.TryGet<TracerData>(move.Tracer, out var data) && data.Transform is { } pose)
                    sum += pose.Position.X + pose.Position.Y;
            return sum;
        }

        // The objects of the domain know what refers to them, so that only an agency has to look for it.
        public override IEnumerable<(string Name, Action Run)> Others => new (string, Action)[]
        {
            ("Scan", () =>
            {
                _found.Clear();
                Agency.CollectReferrers(_wanted, GeoReferences.All, _found);
            }),
        };
    }
}
