using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Benchmarks
{
    /// <summary>
    /// The objects of the domain without a world.
    /// </summary>
    internal class ObjectSubject : Subject
    {
        // Internal
        private Planar.Node[] _nodes;
        private Planar.LinearSegment[] _segments;
        private Tracer<Vector2, float>[] _tracers;


        // Content
        public override void Build(GridNetwork network)
        {
            _nodes = network.Nodes.Select(position => new Planar.Node(position)).ToArray();
            _segments = network.Segments
                .Select(ends => new Planar.LinearSegment(_nodes[ends.From], _nodes[ends.To])).ToArray();
            _tracers = network.Tracers.Select(place =>
            {
                var tracer = new Tracer<Vector2, float>();
                tracer.PlaceOnSegment(_segments[place.Segment], new Location(place.Distance));
                return tracer;
            }).ToArray();
        }

        public override void Move()
        {
            foreach (var tracer in _tracers) tracer.Move(MoveDistance, out _, out _);
        }

        public override double Read()
        {
            var sum = 0d;
            foreach (var tracer in _tracers)
                if (tracer.TryGetTransform(out var position, out _)) sum += position.X + position.Y;
            return sum;
        }

        public override void Dispose()
        {
            foreach (var segment in _segments) segment.Dispose();
            foreach (var node in _nodes) node.Dispose();
        }
    }
}
