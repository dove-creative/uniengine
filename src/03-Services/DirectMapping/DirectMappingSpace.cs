using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Holds textures, models and groups that belong together, and finds them by their ids. Objects are made in a
    /// space, are only connected inside of it, and end with it. On the disk it is a folder with JSON files.
    /// </summary>
    public sealed class DirectMappingSpace : IDisposable
    {
        // Front --------------------
        // Objects
        /// <summary>
        /// The file of objects that were made without one.
        /// </summary>
        public const string DefaultFile = "mapping";
        /// <summary>
        /// The file in the folder that stands for the whole space, for programs that are opened with it.
        /// </summary>
        public const string SpaceFile = FileName.Space + FileName.SpaceExtension;
        public IReadOnlyCollection<IProvider> Providers => _providers.Values.ToArray();
        /// <summary>
        /// The names of the files that the objects are saved in, without their extensions.
        /// </summary>
        public IReadOnlyCollection<string> Files =>
            new SortedSet<string>(_files.Concat(_providers.Values.Select(each => each.File)), FileName.Comparer);

        // Folders
        /// <summary>
        /// Where the space was opened or saved, or null.
        /// </summary>
        public string Folder => _folder?.FullPath;
        /// <summary>
        /// Where the paths of the pictures and models begin, or null while nobody knows where the space itself is. The
        /// space does not open them. A space from somebody else can name any folder, so the application checks it.
        /// </summary>
        public string AssetFolder =>
            Path.IsPathFullyQualified(Assets) ? Path.GetFullPath(Assets)
            : _folder == null ? null
            : Path.GetFullPath(Assets, _folder.FullPath);

        // Property
        public bool IsDisposed { get; private set; }

        // Control
        /// <summary>
        /// The way from the folder of the space to the folder of the pictures and models, with slashes. It is the same
        /// folder when nothing else was said.
        /// </summary>
        public string Assets
        {
            get => _assets;
            set
            {
                if (value == null) throw new ArgumentNullException(nameof(value));
                if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
                    throw new ArgumentException($"'{value}' is no folder.", nameof(value));

                _assets = value.Replace('\\', '/');
            }
        }

        /// <summary>
        /// JSON that an editor keeps with the space, such as where it shows the objects, or null. The space saves it
        /// and does not look into it.
        /// </summary>
        public string EditorData
        {
            get => Editor?.GetRawText();
            set => Editor = value == null
                ? null
                : MappingJson.Guard<JsonElement?>(() => MappingJson.ReadElement(value), nameof(value));
        }

        // Internal
        internal const string OwnFolder = ".";
        internal StreamChanges Changes { get; } = new();
        internal JsonElement? Editor { get; set; }
        private readonly Dictionary<Guid, Provider> _providers = new();
        // Those that stay without objects. The others are there because an object is in them.
        private readonly SortedSet<string> _files = new(FileName.Comparer);
        private MappingFolder _folder;
        private string _assets = OwnFolder;


        // Content --------------------
        // Objects
        /// <summary>
        /// Null when the space has no object with this id, or one of another kind.
        /// </summary>
        public T Find<T>(Guid id) where T : class, IProvider =>
            _providers.TryGetValue(id, out var provider) ? provider as T : null;

        internal bool Has(Guid id) => _providers.ContainsKey(id);

        /// <summary>
        /// The id for a new object. Without a given one, it is one that nothing in the space has.
        /// </summary>
        internal Guid Accept(Guid? id) => Accept(id, Guid.NewGuid);
        internal Guid Accept(Guid? given, Func<Guid> draw)
        {
            ThrowIfDisposed();
            if (given == Guid.Empty) throw new ArgumentException("An empty id tells nothing apart.", "id");
            if (given.HasValue && Has(given.Value))
                throw new ArgumentException($"The space has the id {given} already.", "id");
            if (given.HasValue) return given.Value;

            Guid id;
            do id = draw();
            while (id == Guid.Empty || Has(id));

            return id;
        }

        internal void Add(Provider provider) => _providers.Add(provider.Id, provider);
        internal void Remove(Provider provider) => _providers.Remove(provider.Id);

        // Files
        /// <summary>
        /// Makes a file that also stays without objects. One that was only made for an object goes with it.
        /// </summary>
        public void AddFile(string name)
        {
            ThrowIfDisposed();
            _files.Add(FileName.Check(name, nameof(name)));
        }

        public void RenameFile(string name, string newName)
        {
            var file = FindFile(name);
            var other = FindName(FileName.Check(newName, nameof(newName)));
            if (other != null && other != file)
                throw new ArgumentException($"The space has the file '{other}' already.", nameof(newName));

            var objects = _providers.Values.Where(each => each.File == file).ToArray();
            _files.Remove(file);
            _files.Add(newName);
            foreach (var each in objects) each.File = newName;
        }

        /// <summary>
        /// Ends the objects of the file with it. Those of other files that received from them go on without them.
        /// </summary>
        public void RemoveFile(string name)
        {
            var file = FindFile(name);
            End(_providers.Values.Where(each => each.File == file));
            _files.Remove(file);
        }

        private string FindFile(string name)
        {
            ThrowIfDisposed();
            return FindName(name) ?? throw new ArgumentException($"The space has no file '{name}'.", nameof(name));
        }

        /// <summary>
        /// The name for the file of an object, spelled as the space has it already.
        /// </summary>
        internal string AcceptFile(string name) => FindName(FileName.Check(name, "file")) ?? name;

        private string FindName(string name) =>
            name != null && _files.TryGetValue(name, out var file)
                ? file
                : _providers.Values.FirstOrDefault(each => FileName.Comparer.Equals(each.File, name))?.File;

        // Opening
        /// <summary>
        /// Reads all JSON files of a folder, and space.dmap, which is the one of the space itself. A broken file
        /// is an ArgumentException.
        /// </summary>
        /// <param name="folder">The folder of the space.</param>
        /// <param name="copies">
        /// The names of files that were copied from others of the space. They get new ids for those that others have
        /// already, and pick as before. Without them, the same id in two files is a SameIdException.
        /// </param>
        public static DirectMappingSpace Open(string folder, IEnumerable<string> copies = null)
        {
            var source = new MappingFolder(folder);
            var space = Open(source.Read(), copies);
            space._folder = source;

            return space;
        }

        /// <summary>
        /// Opens a space whose files are not in a folder, such as those that are part of a program.
        /// </summary>
        /// <param name="files">The names of all files without their extensions, and their texts.</param>
        /// <param name="copies">The names of files that were copied from others of the space.</param>
        public static DirectMappingSpace Open(
            IEnumerable<KeyValuePair<string, string>> files,
            IEnumerable<string> copies = null)
        {
            var reader = new SpaceReader(files, copies);
            var space = new DirectMappingSpace();
            try
            {
                reader.Fill(space);
                return space;
            }
            catch
            {
                space.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Makes the space be as the files say, for example as it was before a change. Its objects end and are made
        /// anew, and its folder stays the same. Nothing changes when a file is broken.
        /// </summary>
        /// <param name="files">What Write gave.</param>
        /// <param name="copies">The names of files that were copied from others of the space.</param>
        public void Restore(IEnumerable<KeyValuePair<string, string>> files, IEnumerable<string> copies = null)
        {
            ThrowIfDisposed();
            var reader = new SpaceReader(files, copies);
            // Makes everything once elsewhere, which finds all mistakes before this space changes.
            using (var trial = new DirectMappingSpace()) reader.Fill(trial);

            // Subscribers that fail to take the end do not keep the space from its new objects.
            StreamChanges.RunAll(new Action[]
            {
                () => End(_providers.Values),
                () =>
                {
                    _files.Clear();
                    reader.Fill(this);
                },
            });
        }

        // Saving
        /// <summary>
        /// The texts of all files by their names, with the one of the space itself.
        /// </summary>
        public IReadOnlyDictionary<string, string> Write()
        {
            ThrowIfDisposed();
            var objects = _providers.Values.ToLookup(each => each.File);
            var texts = Files.ToDictionary(
                file => file,
                file => MappingJson.Write(new MappingFileWriter().Write(objects[file])),
                FileName.Comparer);
            texts.Add(FileName.Space, MappingJson.Write(new SpaceFile
            {
                Version = MappingJson.Version,
                Assets = Assets,
                Editor = Editor,
            }));

            return texts;
        }

        /// <summary>
        /// Writes what has changed into the folder. When another program has changed one of these files meanwhile, it
        /// is an IOException and nothing is written.
        /// </summary>
        public void Save()
        {
            ThrowIfDisposed();
            if (_folder == null) throw new InvalidOperationException("The space has no folder yet.");
            _folder.Write(Write());
        }

        /// <summary>
        /// Saves into another folder, which is the one of the space from now on. It must not have JSON files. The
        /// pictures and models stay where they are, and the space still finds them there.
        /// </summary>
        public void Save(string folder)
        {
            ThrowIfDisposed();
            var target = new MappingFolder(folder);
            if (target.FullPath == Folder)
            {
                Save();
                return;
            }

            var before = Assets;
            if (_folder != null && !Path.IsPathFullyQualified(Assets))
                Assets = Path.GetRelativePath(target.FullPath, AssetFolder);
            try
            {
                target.Write(Write());
            }
            catch
            {
                Assets = before;
                throw;
            }

            _folder = target;
        }

        // Other spaces
        /// <summary>
        /// One JSON with objects and all that they receive from, whatever their files are. It is complete by itself,
        /// and gives the same picks in every space that loads it.
        /// </summary>
        /// <param name="providers">Null takes the whole space.</param>
        public string Export(IEnumerable<IProvider> providers = null)
        {
            ThrowIfDisposed();
            var roots = (providers ?? _providers.Values).ToArray();
            if (roots.Any(each => !(each is Provider provider) || provider.Space != this || provider.IsDisposed))
                throw new ArgumentException("Only objects of this space can be exported.", nameof(providers));

            return MappingJson.Write(new MappingFileWriter().WriteAll(roots));
        }

        /// <summary>
        /// Reads a JSON without changing the space, and finds the ids that are there already with other contents. Apply
        /// brings the objects in after the choices are made.
        /// </summary>
        /// <param name="json">What Export gave. It may also point to objects that this space has.</param>
        /// <param name="file">The file for the objects that are new.</param>
        public MappingLoading Read(string json, string file = null)
        {
            ThrowIfDisposed();
            if (json == null) throw new ArgumentNullException(nameof(json));

            var target = AcceptFile(file ?? DefaultFile);
            return new MappingLoading(this, MappingJson.Guard(() => MappingJson.Read(json), nameof(json)), target);
        }

        /// <summary>
        /// Brings the objects of a JSON in without asking. Where an id is there already with other contents, both stay
        /// and look as before.
        /// </summary>
        /// <returns>The objects by the ids that they have in the JSON.</returns>
        public IReadOnlyDictionary<Guid, IProvider> Load(string json, string file = null) => Read(json, file).Apply();

        // Disposal
        internal void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(DirectMappingSpace));
        }

        private void End(IEnumerable<Provider> providers)
        {
            var ended = providers.ToArray();
            Changes.Together(() => StreamChanges.RunAll(ended.Select(each => (Action)each.Dispose)));
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            End(_providers.Values);
        }
    }
}
