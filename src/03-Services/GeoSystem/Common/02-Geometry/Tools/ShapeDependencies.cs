using System.Collections.Generic;

namespace BlackThunder.GeoSystem.Geometry
{
    // What a segment is to the entry that shapes it, and what its shape depends on apart from its ends, so that a cycle
    // can be found.
    internal interface IShapedSegment
    {
        // There is none for a straight line.
        object Shaper { get; }
        // The nodes then depend on the segment, and not the other way around.
        bool MovesEnds { get; }

        void ThrowIfInputsNotEditable();
        void OnInputsChanged();
        void OnShaperChanged();
    }

    internal interface IShapedSegment<TPosition> : IShapedSegment
    {
        ShaperEntry<TPosition> ShaperEntry { get; set; }
    }

    internal interface ISourceShaper
    {
        IEnumerable<IReadOnlySegment> Sources { get; }
    }
}
