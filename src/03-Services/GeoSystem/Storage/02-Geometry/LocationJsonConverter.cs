using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.Storage
{
    public class LocationJsonConverter : JsonConverter<Location>
    {
        public override Location Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var values = GeoJson.ReadObject(
                document.RootElement, nameof(Location.IsForward), nameof(Location.Kind), nameof(Location.Value));
            return new Location(
                GeoJson.ReadSingle(values[nameof(Location.Value)]),
                GeoJson.ReadName<LocationKind>(values[nameof(Location.Kind)]),
                GeoJson.ReadBoolean(values[nameof(Location.IsForward)]));
        }

        public override void Write(Utf8JsonWriter writer, Location value, JsonSerializerOptions options)
        {
            if (!float.IsFinite(value.Value)) throw new JsonException("The place must be finite.");

            writer.WriteStartObject();
            writer.WriteBoolean(nameof(Location.IsForward), value.IsForward);
            writer.WriteString(nameof(Location.Kind), value.Kind.ToString());
            writer.WriteNumber(nameof(Location.Value), value.Value);
            writer.WriteEndObject();
        }
    }
}
