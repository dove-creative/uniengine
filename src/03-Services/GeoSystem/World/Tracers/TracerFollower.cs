using System;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Keeps the Tracers of an ECS World on their tracks when those get another shape, as a Tracer of the domain keeps
    /// itself there.
    /// </summary>
    internal class TracerFollower
    {
        // Internal
        private GeoTracerNetwork _before;
        private GeoTracerNetwork _after;


        // Content
        public TracerFollower(Func<ulong, GeoData> before, Func<ulong, GeoData> after) =>
            (_before, _after) = (new GeoTracerNetwork(before), new GeoTracerNetwork(after));

        /// <summary>
        /// Where a Tracer is after the change. One that measures along its Segment keeps the place there, even when
        /// its Route does not lead there any more.
        /// </summary>
        public TracerData Follow(TracerData tracer)
        {
            var motion = tracer.Route != 0 && tracer.LocationBasis == LocationBasis.Segment
                ? FollowSegment(tracer)
                : new TracerMotion(tracer.Route, tracer.Segment, tracer.Location, tracer.LocationBasis);
            if (tracer.Transform is { } pose) motion.SetPose(pose.Position, pose.Rotation);
            motion.Refresh(ref _after);

            return tracer with
            {
                Route = motion.Route,
                Segment = motion.Segment,
                Location = motion.Location,
                LocationBasis = motion.LocationBasis,
                Transform = motion.HasPose ? new Transform2D(motion.Position, motion.Rotation) : null,
            };
        }

        private TracerMotion FollowSegment(TracerData tracer)
        {
            var before = new TracerMotion(tracer.Route, 0, tracer.Location, tracer.LocationBasis);
            if (!before.Refresh(ref _before)) return before;

            var (segment, local) = (before.TerminalSegment, before.TerminalLocation);
            var rolling = new TracerMotion(0, segment, local, LocationBasis.Segment);
            if (!_after.TryGetRoute(tracer.Route, out var route)) return rolling;
            if (!_after.TryGetSegment(segment, out var source)) return rolling;

            // A Route can lead along the same Segment more than once, and the Tracer stays at the same one of these
            // times. Which one that is cannot be told when the Route has other steps now, so then any of them will do.
            var spansBefore = _before.GetSpans(tracer.Route);
            var time = spansBefore.Take(before.SpanIndex).Count(span => span.Segment == segment);
            var places = _after.GetSpans(tracer.Route)
                .Where(span => span.Segment == segment)
                .Select(span => span.Span.TryToRoute(local, source.Length, route.Length, route.Epsilon, out var place)
                    ? place : (Location?)null)
                .ToArray();
            var isSameTime = places.Length == spansBefore.Count(span => span.Segment == segment);
            var found = isSameTime ? places[time] : places.FirstOrDefault(place => place.HasValue);
            return found is { } location
                ? new TracerMotion(tracer.Route, 0, location, LocationBasis.Segment) : rolling;
        }
    }
}
