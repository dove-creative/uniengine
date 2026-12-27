using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Collects objects for a file, each of them once. The order of their ids decides, so a space always gives the same
    /// text for the same contents, whatever was done to it before.
    /// </summary>
    internal class MappingFileWriter
    {
        // Internal
        private readonly SortedDictionary<Guid, ProviderData> _objects = new();


        // Content --------------------
        // Files
        /// <summary>
        /// Only these objects. What they receive from is in the other files of the space.
        /// </summary>
        public MappingFile Write(IEnumerable<IProvider> providers)
        {
            foreach (var provider in providers) _objects.Add(provider.Id, Describe(provider));
            return ToFile();
        }

        /// <summary>
        /// These objects with all that they receive from.
        /// </summary>
        public MappingFile WriteAll(IEnumerable<IProvider> providers)
        {
            foreach (var provider in providers) Visit(provider);
            return ToFile();

            void Visit(IProvider provider)
            {
                if (_objects.ContainsKey(provider.Id)) return;

                var data = Describe(provider);
                _objects.Add(provider.Id, data);
                foreach (var id in data.References) Visit(provider.Space.Find<IProvider>(id));
            }
        }

        private MappingFile ToFile() => new()
        {
            Version = MappingJson.Version,
            Textures = _objects.Values.OfType<TextureData>().ToList(),
            SubjectTextures = _objects.Values.OfType<SubjectTextureData>().ToList(),
            Models = _objects.Values.OfType<ModelData>().ToList(),
            SubjectModels = _objects.Values.OfType<SubjectModelData>().ToList(),
            LodTextures = ToOptionalList<LodTextureData>(),
            LodModels = ToOptionalList<LodModelData>(),
        };

        // Null is left out of the text.
        private List<T> ToOptionalList<T>() where T : ProviderData =>
            _objects.Values.OfType<T>().ToList() is { Count: > 0 } list ? list : null;

        // Objects
        /// <summary>
        /// One object as it is in a file, without those that it points to.
        /// </summary>
        public static ProviderData Describe(IProvider provider)
        {
            ProviderData data = provider switch
            {
                SingleTexture texture => new TextureData { Source = GetSource(texture.Source) },
                SubjectTexture subject => new SubjectTextureData { Seed = subject.Seed, Streams = GetStreams(subject) },
                SingleModel model => new ModelData
                {
                    ModelPath = model.Source.ModelPath,
                    Texture = GetSource(model.Source.Texture),
                    TextureStream = model.TextureStream?.Provider.Id,
                },
                SubjectModel subject => new SubjectModelData
                {
                    Seed = subject.Seed,
                    Streams = GetStreams(subject),
                    TextureOverride = subject.TextureOverride?.Provider.Id,
                },
                LodTexture lod => new LodTextureData { Levels = GetLevels(lod) },
                LodModel lod => new LodModelData { Levels = GetLevels(lod) },
                _ => throw new NotSupportedException($"There is no place for a {provider.GetType().Name} in a file."),
            };

            (data.Id, data.Name) = (provider.Id, provider.Name);
            return data;
        }

        private static SourceTextureData GetSource(SourceTexture source) =>
            source == null ? null : new SourceTextureData
            {
                TypeTextures = source.TypeTextures.ToDictionary(each => each.Key, each => each.Value),
                Size = source.Size,
            };

        private static List<StreamData> GetStreams<T>(SubjectProvider<T> subject) =>
            subject.Streams.Select(stream => new StreamData
            {
                Id = stream.Provider.Id,
                Key = subject.GetKey(stream),
                Weight = subject.GetWeight(stream),
            }).ToList();

        private static List<LevelData> GetLevels<T>(LodProvider<T> lod) =>
            lod.Streams.Select(stream => new LevelData { Level = lod.GetLevel(stream), Id = stream.Provider.Id })
                .ToList();
    }
}
