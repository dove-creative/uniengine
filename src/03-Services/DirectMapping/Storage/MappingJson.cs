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
    /// The text of a file. Everything that is wrong with one is an ArgumentException for the parameter json.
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
        public static string Write(MappingFile file) => JsonSerializer.Serialize(file, _options);

        /// <summary>
        /// Checks the shape of the file and that no id comes twice, but not what the values mean.
        /// </summary>
        public static MappingFile Read(string json) => Guard(() =>
        {
            var version = JsonSerializer.Deserialize<MappingFileVersion>(json)?.Version;
            if (version != Version)
                throw new JsonException($"Its version is {version}, and only {Version} can be read.");

            var file = JsonSerializer.Deserialize<MappingFile>(json, _options);
            Require(file.Shared, nameof(file.Shared));
            Require(file.Textures, nameof(file.Textures));
            foreach (var each in Require(file.SubjectTextures, nameof(file.SubjectTextures)))
                Require(each.Streams, nameof(each.Streams));
            Require(file.Models, nameof(file.Models));
            foreach (var each in Require(file.SubjectModels, nameof(file.SubjectModels)))
                Require(each.Streams, nameof(each.Streams));

            var ids = new HashSet<Guid>();
            foreach (var each in file.Shared.Concat(file.Objects))
                if (!ids.Add(each.Id)) throw new JsonException($"The id {each.Id} is there twice.");

            return file;
        });

        private static List<T> Require<T>(List<T> list, string name) where T : class =>
            list != null && list.All(each => each != null)
                ? list
                : throw new JsonException($"{name} has null where a value belongs.");

        public static T Guard<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (JsonException error)
            {
                throw new ArgumentException($"The file is broken. {error.Message}", "json", error);
            }
        }
    }
}
