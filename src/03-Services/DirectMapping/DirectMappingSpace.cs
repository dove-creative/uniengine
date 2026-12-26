using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Holds textures, models and groups that belong together, and finds them by their ids. Objects are made in a
    /// space, are only connected inside of it, and end with it.
    /// </summary>
    public sealed class DirectMappingSpace : IDisposable
    {
        // Front
        public IReadOnlyCollection<IProvider> Providers => _providers.Values.ToArray();

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        internal StreamChanges Changes { get; } = new();
        private readonly Dictionary<Guid, Provider> _providers = new();


        // Content --------------------
        // Objects
        /// <summary>
        /// Null when the space has no object with this id, or one of another kind.
        /// </summary>
        public T Find<T>(Guid id) where T : class, IProvider =>
            _providers.TryGetValue(id, out var provider) ? provider as T : null;

        /// <summary>
        /// The id for a new object. Without a given one, it is one that nothing in the space has.
        /// </summary>
        internal Guid Accept(Guid? id) => Accept(id, Guid.NewGuid);
        internal Guid Accept(Guid? given, Func<Guid> draw)
        {
            ThrowIfDisposed();
            if (given == Guid.Empty) throw new ArgumentException("An empty id tells nothing apart.", "id");
            if (given.HasValue && _providers.ContainsKey(given.Value))
                throw new ArgumentException($"The space has the id {given} already.", "id");
            if (given.HasValue) return given.Value;

            Guid id;
            do id = draw();
            while (id == Guid.Empty || _providers.ContainsKey(id));

            return id;
        }

        internal void Add(Provider provider) => _providers.Add(provider.Id, provider);
        internal void Remove(Provider provider) => _providers.Remove(provider.Id);

        // Files
        /// <summary>
        /// Saves objects with all that they receive from as JSON. Of the shared ones among those, only the ids and
        /// names are written, and a space needs them before it loads the file. Without shared ones the file is complete
        /// by itself, and gives the same picks on every computer.
        /// </summary>
        /// <param name="providers">Null saves the whole space.</param>
        /// <param name="shared">What other files have.</param>
        public string Save(IEnumerable<IProvider> providers = null, IEnumerable<IProvider> shared = null)
        {
            ThrowIfDisposed();
            var others = Check(shared ?? Enumerable.Empty<IProvider>(), nameof(shared));
            var roots = providers == null
                ? _providers.Values.Except(others).ToArray()
                : Check(providers, nameof(providers));
            if (roots.Any(others.Contains))
                throw new ArgumentException("An object can either be saved or shared.", nameof(shared));

            return MappingJson.Write(new MappingFileWriter(others).Write(roots));
        }

        private Provider[] Check(IEnumerable<IProvider> providers, string name) => providers.Distinct().Select(each =>
            each is Provider provider && provider.Space == this && !provider.IsDisposed
                ? provider
                : throw new ArgumentException("Only objects of this space can be saved.", name)).ToArray();

        /// <summary>
        /// Reads a file without changing the space, and finds the ids that are there already with other contents. Apply
        /// brings the objects in after the choices are made.
        /// </summary>
        public MappingLoading Read(string json)
        {
            ThrowIfDisposed();
            return new MappingLoading(this, MappingJson.Read(json ?? throw new ArgumentNullException(nameof(json))));
        }

        /// <summary>
        /// Brings the objects of a file in without asking. Where an id is there already with other contents, both stay
        /// and look as before.
        /// </summary>
        /// <returns>The objects by the ids that they have in the file.</returns>
        public IReadOnlyDictionary<Guid, IProvider> Load(string json) => Read(json).Apply();

        // Disposal
        internal void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(DirectMappingSpace));
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            Changes.Together(() =>
                StreamChanges.RunAll(_providers.Values.ToArray().Select(each => (Action)each.Dispose)));
        }
    }
}
