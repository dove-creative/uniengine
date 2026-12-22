using System.Collections.Generic;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// A Tracer on a Route, on a Segment, or derailed when it is on neither.
    /// </summary>
    public record TracerData : GeoData
    {
        // Front
        public override GeoEntity Entity => GeoEntity.Tracer;
        public ulong Route { get; init; }
        public ulong Segment { get; init; }
        /// <summary>
        /// The place along the Route or the Segment that the Tracer is on, whatever its basis.
        /// </summary>
        public Location Location { get; init; }
        /// <summary>
        /// What the Tracer keeps its place on when a Route gets another shape.
        /// </summary>
        public LocationBasis LocationBasis { get; init; }
        public MoveFailureOption MoveFailureOption { get; init; }
        public GeoList<int> ReservedRoutes { get; init; }
        /// <summary>
        /// The pose. A derailed Tracer keeps it, and one that never had any has none.
        /// </summary>
        public Transform2D? Transform { get; init; }
        internal override IEnumerable<ulong> Sources => new[] { Route, Segment };
    }
}
