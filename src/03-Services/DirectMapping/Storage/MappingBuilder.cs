using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Makes objects in a space from what a file says about them. All of them are there before the first connection, so
    /// their order does not matter.
    /// </summary>
    internal class MappingBuilder
    {
        // Front
        /// <summary>
        /// What the ids of the file stand for in the space.
        /// </summary>
        public Dictionary<Guid, IProvider> Targets { get; } = new();

        // Internal
        private readonly DirectMappingSpace _space;
        private readonly List<ProviderData> _unconnected = new();


        // Content
        public MappingBuilder(DirectMappingSpace space) => _space = space;

        public void Create(ProviderData data, Guid id) => Do(data, () =>
        {
            Targets.Add(data.Id, data switch
            {
                TextureData texture => new SingleTexture(_space, GetSource(texture.Source), id, data.Name),
                SubjectTextureData subject => new SubjectTexture(_space, subject.Seed, id, data.Name),
                ModelData model => new SingleModel(_space, GetSource(model), id: id, name: data.Name),
                SubjectModelData subject => new SubjectModel(_space, subject.Seed, id, data.Name),
                _ => throw new NotSupportedException(data.GetType().Name),
            });

            _unconnected.Add(data);
        });

        /// <summary>
        /// Gives an object that is there the contents of the file, so all that receive from it follow.
        /// </summary>
        public void Replace(IProvider provider, ProviderData data)
        {
            provider.Name = data.Name;
            switch (provider)
            {
                case SingleTexture texture:
                    texture.Source = GetSource(((TextureData)data).Source);
                    break;
                case SubjectTexture subject:
                    subject.Restart(((SubjectTextureData)data).Seed);
                    break;
                case SingleModel model:
                    model.TextureStream = null;
                    model.Source = GetSource((ModelData)data);
                    break;
                case SubjectModel subject:
                    subject.TextureOverride = null;
                    subject.Restart(((SubjectModelData)data).Seed);
                    break;
            }

            Targets.Add(data.Id, provider);
            _unconnected.Add(data);
        }

        public void Connect()
        {
            foreach (var data in _unconnected)
            {
                Do(data, () =>
                {
                    switch (data)
                    {
                        case SubjectTextureData subject:
                            AddStreams((SubjectTexture)Targets[data.Id], subject.Streams, FindTexture);
                            break;
                        case ModelData model when model.TextureStream.HasValue:
                            ((SingleModel)Targets[data.Id]).TextureStream = FindTexture(model.TextureStream.Value);
                            break;
                        case SubjectModelData subject:
                            var target = (SubjectModel)Targets[data.Id];
                            AddStreams(target, subject.Streams, id => Find<IModel>(id).ModelStream);
                            if (subject.TextureOverride is { } cover) target.TextureOverride = FindTexture(cover);
                            break;
                    }
                });
            }

            _unconnected.Clear();
        }

        // A key that is taken is refused and not replaced, because a new one would pick differently on each computer.
        private void AddStreams<T>(SubjectProvider<T> subject, List<StreamData> streams, Func<Guid, Stream<T>> find)
        {
            foreach (var each in streams) subject.Add(find(each.Id), each.Weight, each.Key ?? each.Id);
        }

        private TextureStream FindTexture(Guid id) => Find<ITexture>(id).TextureStream;
        private T Find<T>(Guid id) where T : class, IProvider
        {
            if (!Targets.TryGetValue(id, out var provider))
                throw new JsonException($"It points to {id}, which is not there.");

            return provider as T
                ?? throw new JsonException($"It points to {id}, which is a {provider.GetType().Name}.");
        }

        private static SourceModel GetSource(ModelData data) => new(data.ModelPath, GetSource(data.Texture));
        private static SourceTexture GetSource(SourceTextureData data) =>
            data == null ? null : new SourceTexture(data.TypeTextures, data.Size);

        // Tells which object it was.
        private static void Do(ProviderData data, Action action)
        {
            try
            {
                action();
            }
            catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException)
            {
                throw new JsonException($"'{data.Name}' ({data.Id}) cannot be made. {error.Message}", error);
            }
        }
    }
}
