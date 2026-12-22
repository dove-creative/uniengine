using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Reads the network of a TracerMotion from entity data, wherever that comes from. It keeps what it read, so it
    /// has to be cleared when a Node or a Segment changes.
    /// </summary>
    internal readonly struct GeoTracerNetwork : ITracerNetwork
    {
        // Internal
        private readonly Func<ulong, GeoData> _find;
        private readonly Dictionary<ulong, GeoList<ulong>> _nodes;
        private readonly Dictionary<ulong, (TracerSegment Segment, GeoList<Hinge<Vector2, float>> Hinges)> _segments;
        private readonly Dictionary<ulong, (TracerRoute Route, TracerSpan[] Spans)> _routes;


        // Content --------------------
        // Construction
        public GeoTracerNetwork(Func<ulong, GeoData> find) =>
            (_find, _nodes, _segments, _routes) = (find, new(), new(), new());

        public void Clear()
        {
            _nodes.Clear();
            _segments.Clear();
            _routes.Clear();
        }

        // Segments
        public bool TryGetSegment(ulong id, out TracerSegment segment)
        {
            if (_segments.TryGetValue(id, out var known))
            {
                segment = known.Segment;
                return true;
            }

            segment = default;
            if (id == 0 || _find(id) is not SegmentData { Views: null } data) return false;

            var start = GetPosition(data.From);
            var end = GetPosition(data.To);
            segment = new TracerSegment
            {
                From = data.From,
                To = data.To,
                Length = data.Length,
                Epsilon = data.Epsilon ?? UniMath.Epsilon,
                TraversalOptions = data.TraversalOptions,
                HasShape = start.HasValue && end.HasValue && data.Hinges is not { Count: < 2 },
                HingeCount = data.Hinges?.Count ?? 0,
                Start = start ?? default,
                End = end ?? default,
            };
            _segments.Add(id, (segment, data.Hinges ?? default));
            return true;
        }

        private Vector2? GetPosition(ulong node) =>
            node == 0 ? null : (_find(node) as NodeData)?.PlanarPosition;

        public Hinge<Vector2, float> GetHinge(ulong segment, int index) => _segments[segment].Hinges[index];

        // Nodes
        public int GetSegmentCount(ulong node) => GetSegments(node).Count;
        public ulong GetSegment(ulong node, int index) => GetSegments(node)[index];

        private GeoList<ulong> GetSegments(ulong node)
        {
            if (!_nodes.TryGetValue(node, out var segments))
                _nodes.Add(node, segments = (_find(node) as NodeData)?.Segments ?? default);
            return segments;
        }

        // Routes
        public bool TryGetRoute(ulong id, out TracerRoute route)
        {
            if (_routes.TryGetValue(id, out var known))
            {
                route = known.Route;
                return true;
            }

            route = default;
            if (id == 0 || _find(id) is not SegmentData { Views: not null } data) return false;

            var find = _find;
            var spans = TracerSpans.Create(each => find(each) as SegmentData, id);
            route = new TracerRoute
            {
                Length = data.Length, Epsilon = data.Epsilon ?? UniMath.Epsilon, SpanCount = spans.Length,
            };
            _routes.Add(id, (route, spans));
            return true;
        }

        public TracerSpan GetSpan(ulong route, int index) => _routes[route].Spans[index];

        public TracerSpan[] GetSpans(ulong route) =>
            TryGetRoute(route, out _) ? _routes[route].Spans : Array.Empty<TracerSpan>();
    }
}
