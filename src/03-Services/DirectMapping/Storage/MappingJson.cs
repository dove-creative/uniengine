using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using BlackThunder.UniEngine.Utilities.Json;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The texts of the files. Everything that is wrong with one is a JsonException.
    /// </summary>
    internal static class MappingJson
    {
        // Front
        public const int Version = 1;

        // Internal
        private static readonly JsonSerializerOptions _options = new JsonSerializerOptions
        {
            WriteIndented = true,
            NewLine = "\n",
            // Names stay readable in every language.
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
        }.AddUniEngineConverters();


        // Content
        public static string Write<T>(T file) => JsonSerializer.Serialize(file, _options);

        /// <summary>
        /// Checks the shape of the file and that no id comes twice, but not what the values mean.
        /// </summary>
        public static MappingFile Read(string json)
        {
            CheckVersion(json);
            var file = JsonSerializer.Deserialize<MappingFile>(json, _options);
            Require(file.Textures, nameof(file.Textures));
            foreach (var each in Require(file.SubjectTextures, nameof(file.SubjectTextures)))
                Require(each.Streams, nameof(each.Streams));
            Require(file.Models, nameof(file.Models));
            foreach (var each in Require(file.SubjectModels, nameof(file.SubjectModels)))
                Require(each.Streams, nameof(each.Streams));
            foreach (var each in Require(file.LodTextures, nameof(file.LodTextures)))
                Require(each.Levels, nameof(each.Levels));
            foreach (var each in Require(file.LodModels, nameof(file.LodModels)))
                Require(each.Levels, nameof(each.Levels));

            var ids = new HashSet<Guid>();
            foreach (var each in file.Objects)
                if (!ids.Add(each.Id)) throw new JsonException($"The id {each.Id} is there twice.");

            return file;

            List<T> Require<T>(List<T> list, string name) where T : class =>
                list != null && list.All(each => each != null)
                    ? list
                    : throw new JsonException($"{name} has null where a value belongs.");
        }

        public static SpaceFile ReadSpace(string json)
        {
            CheckVersion(json);
            return JsonSerializer.Deserialize<SpaceFile>(json, _options);
        }

        public static JsonElement ReadElement(string json) => JsonSerializer.Deserialize<JsonElement>(json, _options);

        private static void CheckVersion(string json)
        {
            var version = JsonSerializer.Deserialize<MappingFileVersion>(json)?.Version;
            if (version != Version)
                throw new JsonException($"Its version is {version}, and only {Version} can be read.");
        }

        /// <summary>
        /// Turns what is wrong into an ArgumentException for the parameter that the text came with.
        /// </summary>
        public static T Guard<T>(Func<T> read, string parameter)
        {
            try
            {
                return read();
            }
            catch (JsonException error)
            {
                throw new ArgumentException($"The JSON is broken. {error.Message}", parameter, error);
            }
        }
    }
}
