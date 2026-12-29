using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json.Serialization;
using BlackThunder.UniEngine.Utilities.Json;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// A file as it is written. Objects are kept apart by what they are, and point to each other by their ids, also to
    /// those in other files of their space.
    /// </summary>
    [Preserve]
    internal class MappingFile
    {
        [Preserve, JsonRequired] public int Version { get; set; }
        [Preserve] public List<TextureData> Textures { get; set; } = new();
        [Preserve] public List<SubjectTextureData> SubjectTextures { get; set; } = new();
        [Preserve] public List<ModelData> Models { get; set; } = new();
        [Preserve] public List<SubjectModelData> SubjectModels { get; set; } = new();
        // Only written when there are any, so that files without levels stay as they were.
        [Preserve] public List<LodTextureData> LodTextures { get; set; } = new();
        [Preserve] public List<LodModelData> LodModels { get; set; } = new();

        [JsonIgnore]
        public IEnumerable<ProviderData> Objects =>
            Textures.Concat<ProviderData>(SubjectTextures).Concat(Models).Concat(SubjectModels)
                .Concat(LodTextures ?? Enumerable.Empty<ProviderData>())
                .Concat(LodModels ?? Enumerable.Empty<ProviderData>());
    }

    // Reads only the version, so that a later file is refused for that and not for what is new in it.
    [Preserve]
    internal class MappingFileVersion
    {
        [Preserve, JsonRequired] public int Version { get; set; }
    }

    [Preserve]
    internal class ProviderData
    {
        [Preserve, JsonRequired, JsonPropertyOrder(-2)] public Guid Id { get; set; }
        [Preserve, JsonPropertyOrder(-1)] public string Name { get; set; }

        /// <summary>
        /// The ids of all that the object receives from.
        /// </summary>
        [JsonIgnore] public virtual IEnumerable<Guid> References => Enumerable.Empty<Guid>();

        /// <summary>
        /// Whether both give the same at every place, apart from what they receive. The names do not count.
        /// </summary>
        public virtual bool HasContentsOf(ProviderData other) => other.GetType() == GetType();
    }

    [Preserve]
    internal class SourceTextureData
    {
        [Preserve, JsonRequired] public Dictionary<string, string> TypeTextures { get; set; }
        [Preserve, JsonRequired] public Vector2 Size { get; set; }


        public static bool AreSame(SourceTextureData one, SourceTextureData other) =>
            one == null || other == null
                ? one == other
                : one.Size == other.Size
                    && one.TypeTextures.Count == other.TypeTextures.Count
                    && one.TypeTextures.All(each =>
                        other.TypeTextures.TryGetValue(each.Key, out var path) && path == each.Value);
    }

    [Preserve]
    internal class TextureData : ProviderData
    {
        [Preserve, JsonRequired] public SourceTextureData Source { get; set; }


        public override bool HasContentsOf(ProviderData other) =>
            other is TextureData texture && SourceTextureData.AreSame(Source, texture.Source);
    }

    [Preserve]
    internal class ModelData : ProviderData
    {
        [Preserve, JsonRequired] public string ModelPath { get; set; }
        /// <summary>
        /// The texture that the model has itself.
        /// </summary>
        [Preserve] public SourceTextureData Texture { get; set; }
        [Preserve] public Guid? TextureStream { get; set; }

        [JsonIgnore]
        public override IEnumerable<Guid> References =>
            TextureStream.HasValue ? new[] { TextureStream.Value } : base.References;


        public override bool HasContentsOf(ProviderData other) =>
            other is ModelData model
            && ModelPath == model.ModelPath
            && TextureStream == model.TextureStream
            && SourceTextureData.AreSame(Texture, model.Texture);
    }

    [Preserve]
    internal class SubjectTextureData : ProviderData
    {
        [Preserve, JsonRequired] public int Seed { get; set; }
        [Preserve, JsonRequired] public List<StreamData> Streams { get; set; }

        [JsonIgnore] public override IEnumerable<Guid> References => Streams.Select(each => each.Id);


        public override bool HasContentsOf(ProviderData other) =>
            other is SubjectTextureData subject && Seed == subject.Seed && StreamData.AreSame(Streams, subject.Streams);
    }

    [Preserve]
    internal class SubjectModelData : ProviderData
    {
        [Preserve, JsonRequired] public int Seed { get; set; }
        [Preserve, JsonRequired] public List<StreamData> Streams { get; set; }
        [Preserve] public Guid? TextureOverride { get; set; }

        [JsonIgnore]
        public override IEnumerable<Guid> References =>
            Streams.Select(each => each.Id).Concat(
                TextureOverride.HasValue ? new[] { TextureOverride.Value } : base.References);


        public override bool HasContentsOf(ProviderData other) =>
            other is SubjectModelData subject
            && Seed == subject.Seed
            && TextureOverride == subject.TextureOverride
            && StreamData.AreSame(Streams, subject.Streams);
    }

    [Preserve]
    internal abstract class LodData : ProviderData
    {
        [Preserve, JsonRequired] public List<LevelData> Levels { get; set; }

        [JsonIgnore] public override IEnumerable<Guid> References => Levels.Select(each => each.Id);


        public override bool HasContentsOf(ProviderData other) =>
            base.HasContentsOf(other) && LevelData.AreSame(Levels, ((LodData)other).Levels);
    }

    [Preserve]
    internal class LodTextureData : LodData { }

    [Preserve]
    internal class LodModelData : LodData { }

    [Preserve]
    internal class LevelData
    {
        [Preserve, JsonRequired] public int Level { get; set; }
        [Preserve, JsonRequired] public Guid Id { get; set; }


        public static bool AreSame(List<LevelData> one, List<LevelData> other) =>
            Order(one).SequenceEqual(Order(other));

        private static IEnumerable<(int, Guid)> Order(List<LevelData> levels) =>
            levels.Select(each => (each.Level, each.Id)).OrderBy(each => each.Level);
    }

    [Preserve]
    internal class StreamData
    {
        [Preserve, JsonRequired] public Guid Id { get; set; }
        /// <summary>
        /// What the group picks by. It is the Id when a file does not have it.
        /// </summary>
        [Preserve] public Guid? Key { get; set; }
        [Preserve] public float? Weight { get; set; }


        // The order only counts for groups that give all they have.
        public static bool AreSame(List<StreamData> one, List<StreamData> other) =>
            Order(one).SequenceEqual(Order(other));

        private static IEnumerable<(Guid, Guid, float?)> Order(List<StreamData> streams)
        {
            var all = streams.Select(each => (each.Id, each.Key ?? each.Id, each.Weight));
            return streams.Any(each => each.Weight.HasValue) ? all.OrderBy(each => each.Id) : all;
        }
    }
}
