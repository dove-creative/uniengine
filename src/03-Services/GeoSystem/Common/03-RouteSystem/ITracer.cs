using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.RouteSystem
{
    public enum LocationBasis { Route, Segment }
    public enum TracerState { Derailed, Rolling, Tracking }
    public enum MoveFailureOption { Derailed = 0, TrackingFailure = 1 }

    public interface ITracer<TPosition, TRotation>
    {
        IRoute Route { get; }
        IReadOnlySegment<TPosition, TRotation> Segment { get; }
        Location Location { get; }
        /// <summary>
        /// The place along the Route whatever the basis is, or the default one off a Route.
        /// </summary>
        Location RouteLocation { get; }
        LocationBasis LocationBasis { get; }
        bool IsForward { get; set; }
        Wheel Wheel { get; }
        TracerState State { get; }

        bool PlaceOnRoute(IRoute route, Location location = default,
            LocationBasis basis = LocationBasis.Route);
        bool PlaceOnSegment(IReadOnlySegment<TPosition, TRotation> segment, Location location = default);
        void DetachRoute();
        /// <summary>
        /// Puts the tracer beside every track, at a pose of its own. It is derailed there until it is placed again.
        /// </summary>
        void SetTransform(TPosition position, TRotation rotation);
        /// <summary>
        /// Where the tracer is. A derailed one keeps the pose that it was given or that it last had on its track, and
        /// one that never had a pose has none.
        /// </summary>
        bool TryGetTransform(out TPosition position, out TRotation rotation);
        bool Move(float distance, out TracerState endState, out float remaining);
    }
}
