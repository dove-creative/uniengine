using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.World
{
    public record SegmentData : GeoData
    {
        // Front
        public override GeoEntity Entity => GeoEntity.Segment;
        public ulong From { get; init; }
        public ulong To { get; init; }
        public float Length { get; init; }
        public TraversalOptions TraversalOptions { get; init; } = TraversalOptions.Both;
        public float CostPerUnit { get; init; } = 1f;
        public float? Epsilon { get; init; }
        /// <summary>
        /// The shape of a planar Segment that has an entry of a Shaper. A straight one has none, because its ends say
        /// all of it.
        /// </summary>
        public GeoList<Hinge<Vector2, float>>? Hinges { get; init; }
        public Vector3? Up { get; init; }
        /// <summary>
        /// What a Route leads along. Every Route has them, and nothing else.
        /// </summary>
        public GeoList<ViewData>? Views { get; init; }
        internal override IEnumerable<ulong> Sources =>
            new[] { From, To }.Concat((Views ?? default).Select(view => view.Source));
    }
}
