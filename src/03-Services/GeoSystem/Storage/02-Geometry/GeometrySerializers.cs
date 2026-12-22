using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    internal static class GeometrySerializers
    {
        // Segments
        public static readonly IGeoComponentSerializer SegmentEpsilon = new DataSerializer<SegmentData, float>(
            nameof(SegmentData.Epsilon),
            (SegmentData segment, out float epsilon) =>
            {
                epsilon = segment.Epsilon ?? 0f;
                return segment.Epsilon.HasValue;
            },
            (segment, epsilon) => segment with { Epsilon = epsilon }, GeoJson.WriteSingle, GeoJson.ReadSingle);
        public static readonly IGeoComponentSerializer SegmentHinges =
            new DataSerializer<SegmentData, GeoList<Hinge<Vector2, float>>>(
                nameof(SegmentData.Hinges),
                (SegmentData segment, out GeoList<Hinge<Vector2, float>> hinges) =>
                {
                    hinges = segment.Hinges ?? default;
                    return segment.Hinges.HasValue;
                },
                (segment, hinges) => segment with { Hinges = hinges },
                (writer, hinges) => GeoJson.WriteList(writer, hinges, GeoJson.Write),
                element => GeoJson.ReadList(element, GeoJson.Read<Hinge<Vector2, float>>));
        public static readonly IGeoComponentSerializer SegmentUp = new DataSerializer<SegmentData, Vector3>(
            nameof(SegmentData.Up),
            (SegmentData segment, out Vector3 up) =>
            {
                up = segment.Up ?? default;
                return segment.Up.HasValue;
            },
            (segment, up) => segment with { Up = up }, GeoJson.Write, GeoJson.Read<Vector3>);

        // Shapers
        public static readonly IGeoComponentSerializer ShaperReferences =
            new DataSerializer<ShaperData, GeoList<(string Name, ulong Id)>>(
                nameof(ShaperData.References), shaper => shaper.References,
                (shaper, references) => shaper with { References = references },
                (writer, references) => GeoJson.WriteNamed(writer, references, GeoJson.WriteId),
                element => GeoJson.ReadNamed(element, GeoJson.ReadId));
        public static readonly IGeoComponentSerializer ShaperValues =
            new DataSerializer<ShaperData, GeoList<(string Name, float Value)>>(
                nameof(ShaperData.Values), shaper => shaper.Values, (shaper, values) => shaper with { Values = values },
                (writer, values) => GeoJson.WriteNamed(writer, values, GeoJson.WriteSingle),
                element => GeoJson.ReadNamed(element, GeoJson.ReadSingle));

        // Entries
        public static readonly IGeoComponentSerializer EntryShaper = new DataSerializer<ShaperEntryData, ulong>(
            nameof(ShaperEntryData.Shaper), entry => entry.Shaper, (entry, id) => entry with { Shaper = id },
            GeoJson.WriteId, GeoJson.ReadId);
        public static readonly IGeoComponentSerializer EntrySegment = new DataSerializer<ShaperEntryData, ulong>(
            nameof(ShaperEntryData.Segment), entry => entry.Segment, (entry, id) => entry with { Segment = id },
            GeoJson.WriteId, GeoJson.ReadId);
        public static readonly IGeoComponentSerializer EntryValues =
            new DataSerializer<ShaperEntryData, GeoList<(string Name, float Value)>>(
                nameof(ShaperEntryData.Values), entry => entry.Values,
                (entry, values) => entry with { Values = values },
                (writer, values) => GeoJson.WriteNamed(writer, values, GeoJson.WriteSingle),
                element => GeoJson.ReadNamed(element, GeoJson.ReadSingle));
        public static readonly IGeoComponentSerializer EntryHandles =
            new DataSerializer<ShaperEntryData, GeoList<ulong>>(
                nameof(ShaperEntryData.Handles), entry => entry.Handles, (entry, ids) => entry with { Handles = ids },
                NavigationSerializers.WriteIds, NavigationSerializers.ReadIds);

        // Groups
        public static readonly IGeoComponentSerializer GroupHandles = NavigationSerializers.Members(
            nameof(GroupData.Handles), group => group.Handles, (group, list) => group with { Handles = list });
        public static readonly IGeoComponentSerializer GroupShapers = NavigationSerializers.Members(
            nameof(GroupData.Shapers), group => group.Shapers, (group, list) => group with { Shapers = list });
    }
}
