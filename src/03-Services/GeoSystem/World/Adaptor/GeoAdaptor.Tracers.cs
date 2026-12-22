using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.World
{
    // Tracers are put on their tracks in one step as well. The world itself moves them.
    public partial class GeoAdaptor
    {
        // Content --------------------
        // Creation
        /// <summary>
        /// Creates a Tracer that is on no track yet.
        /// </summary>
        public ulong CreateTracer(string kind = GeoKinds.PlanarTracer)
        {
            if (GetConverter(kind).Entity != GeoEntity.Tracer)
                throw new ArgumentException($"{kind} is no Kind of a Tracer.", nameof(kind));

            var id = World.NewId();
            Write(id, new TracerData { Kind = kind });
            return id;
        }

        // Placement
        /// <summary>
        /// Puts a Tracer on a Route. When there is no such place, it stays as it is.
        /// </summary>
        public bool PlaceOnRoute(
            ulong tracer, ulong route, Location location = default, LocationBasis basis = LocationBasis.Route)
        {
            if (basis != LocationBasis.Route && basis != LocationBasis.Segment)
                throw new ArgumentOutOfRangeException(nameof(basis));
            if (GetData<SegmentData>(route).Views == null)
                throw new ArgumentException($"The entity {route} is no Route.", nameof(route));

            return Place(tracer, new TracerMotion(route, 0, location, basis));
        }

        /// <summary>
        /// Puts a Tracer on a Segment alone. When there is no such place, it stays as it is.
        /// </summary>
        public bool PlaceOnSegment(ulong tracer, ulong segment, Location location = default)
        {
            if (GetData<SegmentData>(segment).Views != null)
                throw new ArgumentException("A terminal segment is required.", nameof(segment));

            return Place(tracer, new TracerMotion(0, segment, location, LocationBasis.Segment));
        }

        private bool Place(ulong tracer, TracerMotion motion)
        {
            var data = GetData<TracerData>(tracer);
            var network = new GeoTracerNetwork(id => World.TryGet<GeoData>(id, out var found) ? found : null);
            if (!motion.Refresh(ref network)) return false;

            Write(tracer, data with
            {
                Route = motion.Route,
                Segment = motion.Segment,
                Location = motion.Location,
                LocationBasis = motion.LocationBasis,
                Transform = motion.HasPose ? new Transform2D(motion.Position, motion.Rotation) : data.Transform,
            });
            return true;
        }

        /// <summary>
        /// Takes a Tracer off its track and puts it anywhere.
        /// </summary>
        public void SetTransform(ulong tracer, Vector2 position, float rotation) =>
            Write(tracer, GetData<TracerData>(tracer) with
            {
                Route = 0,
                Segment = 0,
                Location = default,
                LocationBasis = LocationBasis.Route,
                Transform = new Transform2D(position, rotation),
            });

        // Wheels
        public void SetMoveFailureOption(ulong tracer, MoveFailureOption option)
        {
            if (option != MoveFailureOption.Derailed && option != MoveFailureOption.TrackingFailure)
                throw new ArgumentOutOfRangeException(nameof(option));

            Write(tracer, GetData<TracerData>(tracer) with { MoveFailureOption = option });
        }

        /// <summary>
        /// Puts turns behind the ones that a Tracer has reserved for the next junctions.
        /// </summary>
        public void ReserveRoutes(ulong tracer, params int[] turns)
        {
            var data = GetData<TracerData>(tracer);
            Write(tracer, data with { ReservedRoutes = data.ReservedRoutes.Concat(turns).ToArray() });
        }

        private void Write(ulong id, GeoData data)
        {
            var batch = new GeoBatch(World);
            batch.Set(id, data);
            Write(batch);
        }
    }
}
