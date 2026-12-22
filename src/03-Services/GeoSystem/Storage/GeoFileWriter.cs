using System.Collections.Generic;
using System.Text.Json;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    internal class GeoFileWriter
    {
        // Front
        public const string WorldName = "World";
        public const string GroupName = "Group";
        public const string IdName = "Id";
        /// <summary>
        /// The list that has the entities of each sort.
        /// </summary>
        public static readonly IReadOnlyList<(string Name, GeoEntity Entity)> Lists = new[]
        {
            ("Nodes", GeoEntity.Node), ("Segments", GeoEntity.Segment), ("Handles", GeoEntity.Handle),
            ("Shapers", GeoEntity.Shaper), ("ShaperEntries", GeoEntity.ShaperEntry), ("Paths", GeoEntity.Path),
            ("Tracers", GeoEntity.Tracer), ("Groups", GeoEntity.Group),
        };

        // Internal
        private readonly GeoSaveSystem _system;
        private readonly Utf8JsonWriter _writer;


        // Content
        public GeoFileWriter(GeoSaveSystem system, Utf8JsonWriter writer) => (_system, _writer) = (system, writer);

        public void Write(ulong group, GeoStagingWorld entities)
        {
            _writer.WriteStartObject();
            _writer.WriteString(WorldName, _system.World.Id);
            _writer.WriteNumber(GroupName, group);
            foreach (var (name, entity) in Lists)
            {
                _writer.WriteStartArray(name);
                foreach (var (id, data) in entities.Entities)
                    if (data.Entity == entity) Write(entities, id, data.Kind);
                _writer.WriteEndArray();
            }

            _writer.WriteEndObject();
        }

        private void Write(IGeoEcsWorld entities, ulong id, string kind)
        {
            _system.TryGetFormat(kind, out var format);
            _writer.WriteStartObject();
            _writer.WriteNumber(IdName, id);
            _writer.WriteString(nameof(GeoData.Kind), kind);
            foreach (var serializer in format.All)
            {
                if (!serializer.Has(entities, id)) continue;
                _writer.WritePropertyName(serializer.Name);
                serializer.Write(entities, id, _writer);
            }

            _writer.WriteEndObject();
        }
    }
}
