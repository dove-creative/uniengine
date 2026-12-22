using System;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The ways in which one entity points to another. The Segments of a Node are left out, because the ends of the
    /// Segments say the same.
    /// </summary>
    [Flags]
    public enum GeoReferences
    {
        None = 0,
        SegmentEnds = 1 << 0,
        Pins = 1 << 1,
        Views = 1 << 2,
        ShaperReferences = 1 << 3,
        EntryShapers = 1 << 4,
        EntrySegments = 1 << 5,
        EntryHandles = 1 << 6,
        Paths = 1 << 7,
        Tracers = 1 << 8,
        Groups = 1 << 9,
        Entries = EntryShapers | EntrySegments | EntryHandles,
        All = SegmentEnds | Pins | Views | ShaperReferences | Entries | Paths | Tracers | Groups,
    }
}
