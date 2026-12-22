using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// What a TracerMotion reads of an ECS World. Each agency implements it as a struct over its own components, so
    /// that the calculation runs on them without a copy.
    /// </summary>
    public interface ITracerNetwork
    {
        bool TryGetSegment(ulong id, out TracerSegment segment);
        Hinge<Vector2, float> GetHinge(ulong segment, int index);
        int GetSegmentCount(ulong node);
        ulong GetSegment(ulong node, int index);

        bool TryGetRoute(ulong id, out TracerRoute route);
        TracerSpan GetSpan(ulong route, int index);
    }

    /// <summary>
    /// A planar Segment that a Tracer can lie on. It is straight between Start and End unless it has hinges.
    /// </summary>
    public struct TracerSegment
    {
        public ulong From { get; set; }
        public ulong To { get; set; }
        public float Length { get; set; }
        public float Epsilon { get; set; }
        public TraversalOptions TraversalOptions { get; set; }
        /// <summary>
        /// Whether it has places at all. One without both ends or without a shape has none.
        /// </summary>
        public bool HasShape { get; set; }
        public int HingeCount { get; set; }
        public Vector2 Start { get; set; }
        public Vector2 End { get; set; }
    }

    public struct TracerRoute
    {
        public float Length { get; set; }
        public float Epsilon { get; set; }
        public int SpanCount { get; set; }
    }

    /// <summary>
    /// A span of a Route together with the Segment that it lies on.
    /// </summary>
    public readonly struct TracerSpan
    {
        public ulong Segment { get; }
        public RouteSpan Span { get; }


        public TracerSpan(ulong segment, RouteSpan span) => (Segment, Span) = (segment, span);
    }
}
