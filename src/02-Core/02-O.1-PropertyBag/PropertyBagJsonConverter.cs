using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlackThunder.UniEngine.Core
{
    /// <summary>
    /// Writes what is in a <see cref="PropertyBag"/> as one JSON object, and reads it again with the same types.
    /// </summary>
    /// <remarks>
    /// Keys have to be strings. Strings, int, float, booleans and null are written as they are. Every other value is
    /// written by its id, as an object with nothing but an 'Id', and is refused if it has none.
    /// </remarks>
    public class PropertyBagJsonConverter : JsonConverter<PropertyBag>
    {
        // Internal
        private const string Id = "Id";

        private readonly Func<object, string> _getId;
        private readonly Func<string, object> _find;


        // Content --------------------
        // Construction
        /// <summary>Makes a converter that refuses all values that would need an id.</summary>
        public PropertyBagJsonConverter() { }

        /// <param name="getId">Gives the id of a value to write, or null if it has none.</param>
        /// <param name="find">
        /// Finds the value with an id while reading, so it has to be there before. Null if there is none.
        /// </param>
        public PropertyBagJsonConverter(Func<object, string> getId, Func<string, object> find)
        {
            _getId = getId ?? throw new ArgumentNullException(nameof(getId));
            _find = find ?? throw new ArgumentNullException(nameof(find));
        }

        // Writing
        public override void Write(Utf8JsonWriter writer, PropertyBag value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (var property in (IEnumerable<KeyValuePair<object, object>>)value)
            {
                if (!(property.Key is string name))
                    throw new JsonException(
                        $"The key '{property.Key}' is a {property.Key.GetType().Name}. Only strings can be written.");

                writer.WritePropertyName(name);
                WriteValue(writer, name, property.Value);
            }

            writer.WriteEndObject();
        }

        // The name tells the value apart in the message of an exception.
        private void WriteValue(Utf8JsonWriter writer, string name, object value)
        {
            switch (value)
            {
                case null:
                    writer.WriteNullValue();
                    break;

                case string text:
                    writer.WriteStringValue(text);
                    break;

                case bool flag:
                    writer.WriteBooleanValue(flag);
                    break;

                case int number:
                    writer.WriteNumberValue(number);
                    break;

                case float number:
                    if (!float.IsFinite(number))
                        throw new JsonException($"The value '{name}' must be finite.");

                    // JSON has one kind of numbers, so a float always shows that it is one.
                    var digits = number.ToString("R", CultureInfo.InvariantCulture);
                    writer.WriteRawValue(IsFloat(digits) ? digits : digits + ".0");
                    break;

                default:
                    var id = _getId?.Invoke(value);
                    if (string.IsNullOrEmpty(id))
                        throw new JsonException(
                            $"The value '{name}' is a {value.GetType().Name} without an id. Only strings, int, float, "
                            + "booleans and null can be written without one.");

                    writer.WriteStartObject();
                    writer.WriteString(Id, id);
                    writer.WriteEndObject();
                    break;
            }
        }

        // Reading
        public override PropertyBag Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException("The values of a PropertyBag must be an object.");

            var bag = new PropertyBag();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                var name = reader.GetString();
                if (bag.ContainsKey(name))
                    throw new JsonException($"The value '{name}' is there twice.");

                reader.Read();
                ReadValue(ref reader, name, bag);
            }

            return bag;
        }

        private void ReadValue(ref Utf8JsonReader reader, string name, PropertyBag bag)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null:
                    bag.Add<object>(name, null);
                    break;

                case JsonTokenType.String:
                    bag.Add(name, reader.GetString());
                    break;

                case JsonTokenType.True:
                case JsonTokenType.False:
                    bag.Add(name, reader.GetBoolean());
                    break;

                case JsonTokenType.Number:
                    ReadNumber(ref reader);
                    break;

                case JsonTokenType.StartObject:
                    bag.Add(name, ReadReference(ref reader));
                    break;

                default:
                    throw new JsonException($"The value '{name}' cannot be a list.");
            }

            void ReadNumber(ref Utf8JsonReader reader)
            {
                var digits = Encoding.UTF8.GetString(
                    reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan.ToArray());

                if (!IsFloat(digits))
                {
                    if (!reader.TryGetInt32(out var number))
                        throw new JsonException($"The value '{name}' is too large for an int.");

                    bag.Add(name, number);
                    return;
                }

                if (!reader.TryGetSingle(out var single) || !float.IsFinite(single))
                    throw new JsonException($"The value '{name}' is too large for a float.");

                bag.Add(name, single);
            }

            object ReadReference(ref Utf8JsonReader reader)
            {
                if (!reader.Read() || reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals(Id)
                    || !reader.Read() || reader.TokenType != JsonTokenType.String)
                {
                    throw CreateReferenceException();
                }

                var id = reader.GetString();
                if (!reader.Read() || reader.TokenType != JsonTokenType.EndObject) throw CreateReferenceException();

                return _find?.Invoke(id)
                    ?? throw new JsonException($"Nothing was found for the id '{id}' of the value '{name}'.");
            }

            Exception CreateReferenceException() =>
                new JsonException($"The value '{name}' is an object, which must have nothing but an '{Id}'.");
        }

        private static bool IsFloat(string digits) => digits.IndexOfAny(new[] { '.', 'e', 'E' }) >= 0;
    }
}
