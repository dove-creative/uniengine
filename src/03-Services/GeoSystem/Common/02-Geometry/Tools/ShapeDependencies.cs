using System.Collections.Generic;

namespace BlackThunder.GeoSystem.Geometry
{
    // What a shape depends on apart from its ends, so that a cycle can be found.
    internal interface IShapedSegment
    {
        object Shaper { get; }
        // The Nodes then depend on the segment, and not the other way around.
        bool MovesEnds { get; }
    }

    internal interface ISourceShaper
    {
        IEnumerable<IReadOnlySegment> Sources { get; }
    }
}
