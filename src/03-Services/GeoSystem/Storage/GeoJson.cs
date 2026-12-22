using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Reads and writes the values that the components consist of. Whatever is not as it should be is a JsonException.
    /// </summary>
    internal static class GeoJson
    {
        // Internal
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions().AddGeoSystemConverters();


        // Content --------------------
        // Values with a converter
        public static void Write<T>(Utf8JsonWriter writer, T value) => JsonSerializer.Serialize(writer, value, Options);
        public static T Read<T>(JsonElement element) => element.ValueKind != JsonValueKind.Null
            ? JsonSerializer.Deserialize<T>(element.GetRawText(), Options)
            : throw new JsonException("A value is missing.");

        // Numbers
        public static void WriteSingle(Utf8JsonWriter writer, float value) => writer.WriteNumberValue(value);
        public static float ReadSingle(JsonElement element) =>
            element.ValueKind == JsonValueKind.Number && element.TryGetSingle(out var value) && float.IsFinite(value)
                ? value : throw new JsonException("A finite number was expected.");
        public static int ReadInteger(JsonElement element) =>
            element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var value)
                ? value : throw new JsonException("A whole number was expected.");
        public static bool ReadBoolean(JsonElement element) =>
            element.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? element.GetBoolean() : throw new JsonException("True or false was expected.");

        // Ids
        public static void WriteId(Utf8JsonWriter writer, ulong id) => writer.WriteNumberValue(id);
        public static ulong ReadId(JsonElement element) =>
            element.ValueKind == JsonValueKind.Number && element.TryGetUInt64(out var id)
                ? id : throw new JsonException("An id was expected.");

        // Names
        public static void WriteName<T>(Utf8JsonWriter writer, T value) where T : struct, Enum =>
            writer.WriteStringValue(value.ToString());
        public static T ReadName<T>(JsonElement element) where T : struct, Enum
        {
            var name = ReadText(element);
            foreach (T value in Enum.GetValues(typeof(T)))
                if (value.ToString() == name) return value;

            throw new JsonException($"There is no {typeof(T).Name} {name}.");
        }

        public static string ReadText(JsonElement element) => element.ValueKind == JsonValueKind.String
            ? element.GetString() : throw new JsonException("A text was expected.");

        // Lists
        public static void WriteList<T>(Utf8JsonWriter writer, GeoList<T> items, Action<Utf8JsonWriter, T> write)
        {
            writer.WriteStartArray();
            foreach (var item in items) write(writer, item);
            writer.WriteEndArray();
        }

        public static GeoList<T> ReadList<T>(JsonElement element, Func<JsonElement, T> read) =>
            ReadArray(element).Select(read).ToArray();

        public static JsonElement[] ReadArray(JsonElement element) => element.ValueKind == JsonValueKind.Array
            ? element.EnumerateArray().ToArray() : throw new JsonException("A list was expected.");

        // Objects
        public static void WriteNamed<T>(
            Utf8JsonWriter writer, GeoList<(string Name, T Value)> items, Action<Utf8JsonWriter, T> write)
        {
            writer.WriteStartObject();
            foreach (var (name, value) in items)
            {
                writer.WritePropertyName(name);
                write(writer, value);
            }

            writer.WriteEndObject();
        }

        public static GeoList<(string Name, T Value)> ReadNamed<T>(JsonElement element, Func<JsonElement, T> read) =>
            GeoList.OfNamed(
                ReadObject(element, StringComparer.Ordinal).ToDictionary(each => each.Key, each => read(each.Value)));

        /// <summary>
        /// Reads an object whose names have no case, as in all converters of UniEngine.
        /// </summary>
        public static Dictionary<string, JsonElement> ReadObject(JsonElement element) =>
            ReadObject(element, StringComparer.OrdinalIgnoreCase);

        private static Dictionary<string, JsonElement> ReadObject(JsonElement element, StringComparer comparer)
        {
            if (element.ValueKind != JsonValueKind.Object) throw new JsonException("An object was expected.");

            var properties = new Dictionary<string, JsonElement>(comparer);
            foreach (var property in element.EnumerateObject())
                if (!properties.TryAdd(property.Name, property.Value))
                    throw new JsonException($"The '{property.Name}' value is duplicated.");
            return properties;
        }

        /// <summary>
        /// Reads an object that has exactly the given values.
        /// </summary>
        public static Dictionary<string, JsonElement> ReadObject(JsonElement element, params string[] names)
        {
            var properties = ReadObject(element);
            foreach (var name in names)
                if (!properties.ContainsKey(name)) throw new JsonException($"The '{name}' value is missing.");
            foreach (var name in properties.Keys)
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    throw new JsonException($"The '{name}' value is not supported.");
            return properties;
        }
    }
}
