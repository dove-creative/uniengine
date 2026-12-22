using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Converts a hinge whose position and rotation have converters.
    /// </summary>
    public class HingeJsonConverter<TPosition, TRotation> : JsonConverter<Hinge<TPosition, TRotation>>
    {
        // Internal
        private const string Position = nameof(Hinge<TPosition, TRotation>.Position);
        private const string Rotation = nameof(Hinge<TPosition, TRotation>.Rotation);
        private const string Distance = nameof(Hinge<TPosition, TRotation>.Distance);


        // Content
        public override Hinge<TPosition, TRotation> Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var values = GeoJson.ReadObject(document.RootElement, Position, Rotation, Distance);
            return new Hinge<TPosition, TRotation>(
                ReadValue<TPosition>(values[Position], options),
                ReadValue<TRotation>(values[Rotation], options),
                GeoJson.ReadSingle(values[Distance]));
        }

        private T ReadValue<T>(JsonElement element, JsonSerializerOptions options) => typeof(T) == typeof(float)
            ? (T)(object)GeoJson.ReadSingle(element) : JsonSerializer.Deserialize<T>(element.GetRawText(), options);

        public override void Write(
            Utf8JsonWriter writer, Hinge<TPosition, TRotation> value, JsonSerializerOptions options)
        {
            if (!float.IsFinite(value.Distance) || value.Rotation is float.NaN or float.PositiveInfinity
                or float.NegativeInfinity) throw new JsonException("The values of a hinge must be finite.");

            writer.WriteStartObject();
            writer.WritePropertyName(Position);
            JsonSerializer.Serialize(writer, value.Position, options);
            writer.WritePropertyName(Rotation);
            JsonSerializer.Serialize(writer, value.Rotation, options);
            writer.WriteNumber(Distance, value.Distance);
            writer.WriteEndObject();
        }
    }
}
