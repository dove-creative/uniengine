using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.GeoSystem.World
{
    public record NodeData : GeoData
    {
        // Front
        public override GeoEntity Entity => GeoEntity.Node;
        /// <summary>
        /// The Segments that end here, in the order of their connection. Routes are not among them.
        /// </summary>
        public GeoList<ulong> Segments { get; init; }
        public Vector2? PlanarPosition { get; init; }
        public Vector3? SolidPosition { get; init; }
        /// <summary>
        /// What a Hold is pinned to. Every Hold has it, and nothing else.
        /// </summary>
        public PinData? Pin { get; init; }
        internal override IEnumerable<ulong> Sources =>
            Pin is { } pin ? new[] { pin.Node, pin.Segment } : Array.Empty<ulong>();
    }
}
