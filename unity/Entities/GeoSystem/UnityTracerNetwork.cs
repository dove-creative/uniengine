using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Mathematics;
using Unity.Collections;
using Unity.Entities;

namespace BlackThunder.GeoSystem.World.Unity
{
    /// <summary>
    /// Reads the network of a TracerMotion straight from the components.
    /// </summary>
    internal struct UnityTracerNetwork : ITracerNetwork
    {
        // Internal --------------------
        [ReadOnly] private NativeHashMap<ulong, Entity> _entities;
        [ReadOnly] private BufferLookup<NodeLink> _links;
        [ReadOnly] private ComponentLookup<PlanarPosition> _positions;
        [ReadOnly] private ComponentLookup<SegmentEnds> _ends;
        [ReadOnly] private ComponentLookup<SegmentEpsilon> _epsilons;
        [ReadOnly] private BufferLookup<PlanarHinge> _hinges;
        [ReadOnly] private BufferLookup<RoutePiece> _pieces;

        // A motion asks for the same Segment again and again.
        private ulong _segmentId;
        private TracerSegment _segment;


        // Content --------------------
        // Construction
        public UnityTracerNetwork(ComponentSystemBase system, NativeHashMap<ulong, Entity> entities) : this()
        {
            _entities = entities;
            _links = system.GetBufferLookup<NodeLink>(true);
            _positions = system.GetComponentLookup<PlanarPosition>(true);
            _ends = system.GetComponentLookup<SegmentEnds>(true);
            _epsilons = system.GetComponentLookup<SegmentEpsilon>(true);
            _hinges = system.GetBufferLookup<PlanarHinge>(true);
            _pieces = system.GetBufferLookup<RoutePiece>(true);
        }

        // Segments
        public bool TryGetSegment(ulong id, out TracerSegment segment)
        {
            segment = _segment;
            if (id != 0 && id == _segmentId) return true;

            segment = default;
            if (!_entities.TryGetValue(id, out var target) || !_ends.TryGetComponent(target, out var ends)
                || _pieces.HasBuffer(target)) return false;

            var hasStart = TryGetPosition(ends.From, out var start);
            var hasEnd = TryGetPosition(ends.To, out var end);
            var hasHinges = _hinges.TryGetBuffer(target, out var hinges);
            segment = new TracerSegment
            {
                From = ends.From,
                To = ends.To,
                Length = ends.Length,
                Epsilon = GetEpsilon(target),
                TraversalOptions = ends.TraversalOptions,
                HasShape = hasStart && hasEnd && (!hasHinges || hinges.Length >= 2),
                HingeCount = hasHinges ? hinges.Length : 0,
                Start = start,
                End = end,
            };
            (_segmentId, _segment) = (id, segment);
            return true;
        }

        private bool TryGetPosition(ulong node, out Vector2 position)
        {
            position = default;
            if (!_entities.TryGetValue(node, out var target) || !_positions.TryGetComponent(target, out var planar))
                return false;

            position = new Vector2(planar.Value.x, planar.Value.y);
            return true;
        }

        private float GetEpsilon(Entity target) =>
            _epsilons.TryGetComponent(target, out var epsilon) ? epsilon.Value : UniMath.Epsilon;

        public Hinge<Vector2, float> GetHinge(ulong segment, int index)
        {
            var hinge = _hinges[_entities[segment]][index];
            return new Hinge<Vector2, float>(
                new Vector2(hinge.Position.x, hinge.Position.y), hinge.Rotation, hinge.Distance);
        }

        // Nodes
        public int GetSegmentCount(ulong node) =>
            _entities.TryGetValue(node, out var target) && _links.TryGetBuffer(target, out var links)
                ? links.Length : 0;
        public ulong GetSegment(ulong node, int index) => _links[_entities[node]][index].Segment;

        // Routes
        public bool TryGetRoute(ulong id, out TracerRoute route)
        {
            route = default;
            if (!_entities.TryGetValue(id, out var target) || !_pieces.TryGetBuffer(target, out var pieces))
                return false;

            route = new TracerRoute
            {
                Length = _ends[target].Length, Epsilon = GetEpsilon(target), SpanCount = pieces.Length,
            };
            return true;
        }

        public TracerSpan GetSpan(ulong route, int index) => _pieces[_entities[route]][index].Value;
    }
}
