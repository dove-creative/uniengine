using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// The checked contents of a file.
    /// </summary>
    internal class GeoFile
    {
        public ulong Group { get; }
        public GeoStagingWorld Entities { get; }
        /// <summary>
        /// The JSON values of each entity by name. They last as long as the document.
        /// </summary>
        public Dictionary<ulong, Dictionary<string, JsonElement>> Values { get; } = new();


        public GeoFile(ulong group, GeoStagingWorld entities) => (Group, Entities) = (group, entities);
    }

    internal class GeoFileReader
    {
        // Internal
        private readonly GeoSaveSystem _system;


        // Content
        public GeoFileReader(GeoSaveSystem system) => _system = system;

        /// <summary>
        /// Reads a file into an empty staging world.
        /// </summary>
        public GeoFile Read(JsonElement root, GeoStagingWorld entities)
        {
            var names = GeoFileWriter.Lists.Select(list => list.Name)
                .Prepend(GeoFileWriter.GroupName).Prepend(GeoFileWriter.WorldName).ToArray();
            var lists = GeoJson.ReadObject(root, names);
            if (GeoSaveSystem.ReadGuid(lists[GeoFileWriter.WorldName]) != _system.World.Id)
                throw new JsonException("It belongs to another world.");

            var file = new GeoFile(GeoJson.ReadId(lists[GeoFileWriter.GroupName]), entities);
            using (entities.BeginChange())
            {
                foreach (var (name, entity) in GeoFileWriter.Lists)
                    foreach (var element in GeoJson.ReadArray(lists[name])) AddEntity(file, element, entity);
                foreach (var (id, values) in file.Values) ReadComponents(file, id, values);
            }

            new GeoFileValidator(_system, file).Validate();
            return file;
        }

        private void AddEntity(GeoFile file, JsonElement element, GeoEntity entity)
        {
            var values = GeoJson.ReadObject(element);
            if (!values.Remove(GeoFileWriter.IdName, out var idValue)) throw new JsonException("An entity has no id.");
            var id = GeoJson.ReadId(idValue);
            if (id == 0 || id == ulong.MaxValue) throw new JsonException($"No entity can have the id {id}.");
            if (!values.Remove(nameof(GeoData.Kind), out var kindValue))
                throw new JsonException($"The entity {id} has no Kind.");
            var kind = GeoJson.ReadText(kindValue);
            if (!_system.TryGetFormat(kind, out var format)) throw new JsonException($"There is no Kind {kind}.");
            if (format.Entity != entity) throw new JsonException($"The entity {id} is in the wrong list.");
            if (!file.Values.TryAdd(id, values)) throw new JsonException($"Two entities have the id {id}.");

            foreach (var (serializer, isRequired) in format.Common)
                if (isRequired && !values.ContainsKey(serializer.Name))
                    throw new JsonException($"The entity {id} has no {serializer.Name}.");
            foreach (var name in values.Keys)
                if (!format.All.Select(serializer => serializer.Name).Contains(name, StringComparer.OrdinalIgnoreCase))
                    throw new JsonException($"The entity {id} cannot have a {name}.");
            file.Entities.Set(id, format.CreateData(kind));
        }

        private void ReadComponents(GeoFile file, ulong id, Dictionary<string, JsonElement> values)
        {
            file.Entities.TryGetKind(id, out _, out var kind);
            _system.TryGetFormat(kind, out var format);
            foreach (var serializer in format.All)
            {
                if (!values.TryGetValue(serializer.Name, out var value)) continue;

                try
                {
                    serializer.Read(file.Entities, id, value);
                }
                catch (Exception error) when (error is JsonException or ArgumentException or FormatException
                    or InvalidOperationException or OverflowException)
                {
                    throw new JsonException(
                        $"The {serializer.Name} of the entity {id} is broken. {error.Message}", error);
                }
            }
        }
    }
}
