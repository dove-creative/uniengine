using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Saves the groups of an ECS World as JSON and loads them again. A group has its members in its file, together
    /// with everything that they are made from.
    /// </summary>
    public class GeoSaveSystem
    {
        // Front
        public IGeoEcsWorld World { get; }

        // Internal
        private readonly Dictionary<string, GeoKindFormat> _formats = GeoKindFormat.CreateBuiltIns();


        // Content --------------------
        // Construction
        public GeoSaveSystem(IGeoEcsWorld world) => World = world ?? throw new ArgumentNullException(nameof(world));

        /// <summary>
        /// Adds a user Kind with the components that it has beside those of its sort.
        /// </summary>
        public void AddKind(string kind, GeoEntity entity, params IGeoComponentSerializer[] serializers)
        {
            if (string.IsNullOrEmpty(kind)) throw new ArgumentException("A Kind is required.", nameof(kind));
            if (serializers == null) throw new ArgumentNullException(nameof(serializers));
            if (_formats.ContainsKey(kind))
                throw new ArgumentException($"The Kind {kind} is there already.", nameof(kind));

            var format = GeoKindFormat.CreateOfUser(entity, serializers.ToArray());
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                GeoFileWriter.IdName, nameof(GeoData.Kind),
            };
            foreach (var serializer in format.All)
                if (!names.Add(serializer.Name))
                    throw new ArgumentException($"The Kind {kind} has two {serializer.Name}.", nameof(serializers));

            _formats.Add(kind, format);
        }

        internal bool TryGetFormat(string kind, out GeoKindFormat format) => _formats.TryGetValue(kind, out format);

        // Worlds --------------------
        /// <summary>
        /// Saves what the world itself has to know. Its entities go into the files of the groups.
        /// </summary>
        public string SaveWorld() => Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString(nameof(World.Id), World.Id);
            writer.WriteNumber(nameof(World.NextId), World.NextId);
            writer.WriteEndObject();
        });

        /// <summary>
        /// Makes an empty world the one that was saved.
        /// </summary>
        public void LoadWorld(string json) => Read(json, root =>
        {
            var values = GeoJson.ReadObject(root, nameof(World.Id), nameof(World.NextId));
            var nextId = GeoJson.ReadId(values[nameof(World.NextId)]);
            if (nextId == 0) throw new JsonException("The next id has to be 1 at least.");
            var id = ReadGuid(values[nameof(World.Id)]);
            return (Action)(() => World.Restore(id, nextId));
        })();

        // Groups --------------------
        /// <summary>
        /// Saves a group with all of its members and all groups in it.
        /// </summary>
        public string Save(ulong group) => SaveMembers(group, null);

        /// <summary>
        /// Saves a group with only some of its members, or of the members of the groups in it. A group among them
        /// stands for all that it has.
        /// </summary>
        public string Save(ulong group, IEnumerable<ulong> members) =>
            SaveMembers(group, members ?? throw new ArgumentNullException(nameof(members)));

        private string SaveMembers(ulong group, IEnumerable<ulong> members)
        {
            using var entities = new GeoStagingWorld(World, true);
            new GeoSelection(this, entities).Add(group, members);
            return Write(writer => new GeoFileWriter(this, writer).Write(group, entities));
        }

        /// <summary>
        /// Loads a group. An entity that the world has already becomes one with that of the file, whose inputs have to
        /// be the same. When anything is wrong, the world stays as it is.
        /// </summary>
        /// <returns>The id of the group.</returns>
        public ulong Load(string json) => Read(json, root =>
        {
            using var entities = new GeoStagingWorld(World, false);
            var file = new GeoFileReader(this).Read(root, entities);
            // It uses the document until everything is written.
            new GeoMerger(this, file).Merge().WriteAlone();
            return file.Group;
        });

        // JSON --------------------
        private static string Write(Action<Utf8JsonWriter> write)
        {
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer)) write(writer);
            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }

        private static T Read<T>(string json, Func<JsonElement, T> read)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));

            try
            {
                using var document = JsonDocument.Parse(json);
                return read(document.RootElement);
            }
            catch (JsonException error)
            {
                throw new ArgumentException($"The data is broken. {error.Message}", nameof(json), error);
            }
        }

        internal static Guid ReadGuid(JsonElement element) => Guid.TryParse(GeoJson.ReadText(element), out var id)
            ? id : throw new JsonException("The id of a world was expected.");
    }
}
