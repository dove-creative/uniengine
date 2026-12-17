using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.LineCraft
{
    // The parent line, moved beside itself to where the given points say. It draws its own segment there.
    internal class SupportLine : Line
    {
        // Internal
        private readonly Blueprint _blueprint;
        private readonly Point[] _through;
        private readonly Route<Vector3, Quaternion> _route;
        private readonly List<Node> _nodes = new();
        private readonly List<LinearSegment> _legs = new();


        // Content --------------------
        // Construction
        public SupportLine(Blueprint blueprint, Line parent, Point[] through)
            : base(new Route<Vector3, Quaternion>(), parent, GetSources(blueprint, parent, through))
        {
            (_blueprint, _through) = (blueprint, through);
            _route = (Route<Vector3, Quaternion>)Segment;
            Refresh();
        }

        // The first two Base Lines decide about the place and the turn of every other line.
        private static Line[] GetSources(Blueprint blueprint, Line parent, Point[] through) =>
            blueprint.BaseLines.Take(2).Append(parent).Concat(through.Select(point => point.Line)).Distinct().ToArray();

        // Path
        private protected override LinePath FindPath()
        {
            if (_through.Any(point => point.IsDisposed))
            {
                Dispose();
                return LinePath.Empty;
            }

            var path = _blueprint.FindPath(Parent, _through);
            Draw(path);

            return path;
        }

        private void Draw(LinePath path)
        {
            if (_nodes.Count != path.Stops.Count)
            {
                Clear();
                _nodes.AddRange(path.Stops.Select(stop => new Node(stop.Position)));

                for (int i = 1; i < _nodes.Count; i++)
                {
                    _legs.Add(new LinearSegment(_nodes[i - 1], _nodes[i]));
                    _route.Append(new SegmentView(_legs[i - 1], true));
                }
            }

            for (int i = 0; i < _nodes.Count; i++) _nodes[i].Position = path.Stops[i].Position;
            foreach (var leg in _legs) leg.Up = path.Up;
        }

        private void Clear()
        {
            _route.Clear();
            foreach (var leg in _legs) leg.Dispose();
            foreach (var node in _nodes) node.Dispose();
            _legs.Clear();
            _nodes.Clear();
        }

        // Lifetime
        private protected override void OnDisposed()
        {
            _blueprint.Remove(this);
            Clear();
            _route.Dispose();
        }
    }
}
