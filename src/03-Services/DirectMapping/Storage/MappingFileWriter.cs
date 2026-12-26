using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Collects objects with all that they receive from, each of them once.
    /// </summary>
    internal class MappingFileWriter
    {
        // Internal
        private readonly MappingFile _file = new() { Version = MappingJson.Version };
        private readonly HashSet<IProvider> _shared;
        private readonly HashSet<IProvider> _written = new();


        // Content --------------------
        // Files
        public MappingFileWriter(IEnumerable<IProvider> shared) => _shared = new HashSet<IProvider>(shared);

        public MappingFile Write(IEnumerable<IProvider> providers)
        {
            foreach (var provider in providers) Add(provider);
            return _file;
        }

        private void Add(IProvider provider)
        {
            if (!_written.Add(provider)) return;
            if (_shared.Contains(provider))
            {
                _file.Shared.Add(new ProviderData { Id = provider.Id, Name = provider.Name });
                return;
            }

            var data = Describe(provider);
            switch (data)
            {
                case TextureData texture: _file.Textures.Add(texture); break;
                case SubjectTextureData subject: _file.SubjectTextures.Add(subject); break;
                case ModelData model: _file.Models.Add(model); break;
                case SubjectModelData subject: _file.SubjectModels.Add(subject); break;
            }

            foreach (var id in data.References) Add(provider.Space.Find<IProvider>(id));
        }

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
    }
}
