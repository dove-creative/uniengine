using System;
using System.Text.Json;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    internal static class NavigationSerializers
    {
        // Front --------------------
        // Nodes
        public static readonly IGeoComponentSerializer NodeSegments = new DataSerializer<NodeData, GeoList<ulong>>(
            nameof(NodeData.Segments), node => node.Segments, (node, ids) => node with { Segments = ids },
            WriteIds, ReadIds);

        // Segments
        public static readonly IGeoComponentSerializer SegmentFrom = new DataSerializer<SegmentData, ulong>(
            nameof(SegmentData.From), segment => segment.From, (segment, id) => segment with { From = id },
            GeoJson.WriteId, GeoJson.ReadId);
        public static readonly IGeoComponentSerializer SegmentTo = new DataSerializer<SegmentData, ulong>(
            nameof(SegmentData.To), segment => segment.To, (segment, id) => segment with { To = id },
            GeoJson.WriteId, GeoJson.ReadId);
        public static readonly IGeoComponentSerializer SegmentLength = new DataSerializer<SegmentData, float>(
            nameof(SegmentData.Length), segment => segment.Length,
            (segment, length) => segment with { Length = length }, GeoJson.WriteSingle, GeoJson.ReadSingle);
        public static readonly IGeoComponentSerializer SegmentOptions =
            new DataSerializer<SegmentData, TraversalOptions>(
                nameof(SegmentData.TraversalOptions), segment => segment.TraversalOptions,
                (segment, options) => segment with { TraversalOptions = options },
                (writer, options) => writer.WriteNumberValue((int)options),
                element => (TraversalOptions)GeoJson.ReadInteger(element));
        // Files without it, as those from before it existed, have the usual cost.
        public static readonly IGeoComponentSerializer SegmentCost = new DataSerializer<SegmentData, float>(
            nameof(SegmentData.CostPerUnit),
            (SegmentData segment, out float cost) =>
            {
                cost = segment.CostPerUnit;
                return cost != 1f;
            },
            (segment, cost) => segment with { CostPerUnit = cost }, GeoJson.WriteSingle, GeoJson.ReadSingle);

        // Paths
        public static readonly IGeoComponentSerializer PathFrom = new DataSerializer<PathData, ulong>(
            nameof(PathData.From), path => path.From, (path, id) => path with { From = id },
            GeoJson.WriteId, GeoJson.ReadId);
        public static readonly IGeoComponentSerializer PathArrows = new DataSerializer<PathData, GeoList<ulong>>(
            nameof(PathData.Arrows), path => path.Arrows, (path, ids) => path with { Arrows = ids },
            WriteIds, ReadIds);

        // Groups
        public static readonly IGeoComponentSerializer GroupNodes = Members(
            nameof(GroupData.Nodes), group => group.Nodes, (group, list) => group with { Nodes = list });
        public static readonly IGeoComponentSerializer GroupSegments = Members(
            nameof(GroupData.Segments), group => group.Segments, (group, list) => group with { Segments = list });
        public static readonly IGeoComponentSerializer GroupPaths = Members(
            nameof(GroupData.Paths), group => group.Paths, (group, list) => group with { Paths = list });
        public static readonly IGeoComponentSerializer GroupChildren = Members(
            nameof(GroupData.ChildGroups), group => group.ChildGroups,
            (group, list) => group with { ChildGroups = list });


        // Content --------------------
        // Ids
        public static void WriteIds(Utf8JsonWriter writer, GeoList<ulong> ids) =>
            GeoJson.WriteList(writer, ids, GeoJson.WriteId);
        public static GeoList<ulong> ReadIds(JsonElement element) => GeoJson.ReadList(element, GeoJson.ReadId);

        // Members
        /// <summary>
        /// A list of a group, with an [id, index] for each member.
        /// </summary>
        public static IGeoComponentSerializer Members(
            string name,
            Func<GroupData, GeoList<(ulong Id, int Index)>> get,
            Func<GroupData, GeoList<(ulong Id, int Index)>, GroupData> set) =>
            new DataSerializer<GroupData, GeoList<(ulong Id, int Index)>>(name, get, set,
                (writer, members) => GeoJson.WriteList(writer, members, WriteMember),
                element => GeoJson.ReadList(element, ReadMember));

        private static void WriteMember(Utf8JsonWriter writer, (ulong Id, int Index) member)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(member.Id);
            writer.WriteNumberValue(member.Index);
            writer.WriteEndArray();
        }

        private static (ulong Id, int Index) ReadMember(JsonElement element)
        {
            var values = GeoJson.ReadArray(element);
            if (values.Length != 2) throw new JsonException("A member of a group is an id and an index.");
            return (GeoJson.ReadId(values[0]), GeoJson.ReadInteger(values[1]));
        }
    }
}
