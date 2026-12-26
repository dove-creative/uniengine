using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// A file that was read for a space and is not in it yet. Leaving it alone changes nothing.
    /// </summary>
    public sealed class MappingLoading
    {
        // Front
        /// <summary>
        /// The ids that are in the space already with other contents. Those with the same contents become one without a
        /// question.
        /// </summary>
        public IReadOnlyList<MappingConflict> Conflicts { get; }

        // Internal
        private readonly DirectMappingSpace _space;
        private readonly MappingFile _file;
        private bool _isApplied;


        // Content --------------------
        // Reading
        internal MappingLoading(DirectMappingSpace space, MappingFile file)
        {
            (_space, _file) = (space, file);
            CheckShared();
            var loaded = MappingJson.Guard(Preview);
            Conflicts = FindConflicts()
                .Select(each => new MappingConflict(_space.Find<IProvider>(each.Id), loaded[each.Id]))
                .ToList().AsReadOnly();
        }

        private void CheckShared()
        {
            var missing = _file.Shared.Where(each => _space.Find<IProvider>(each.Id) == null).ToArray();
            if (missing.Length == 0) return;

            throw new ArgumentException(
                "The space does not have these shared objects of the file: "
                + string.Join(", ", missing.Select(each => $"'{each.Name}' ({each.Id})")),
                "json");
        }

        // Makes everything once in a space of its own, which finds all mistakes before the real one changes.
        private Dictionary<Guid, IProvider> Preview()
        {
            var space = new DirectMappingSpace();
            var shared = new MappingBuilder(space);
            var copies = new MappingFileWriter(Enumerable.Empty<IProvider>())
                .Write(_file.Shared.Select(each => _space.Find<IProvider>(each.Id)));
            var ids = new HashSet<Guid>(_file.Objects.Select(each => each.Id));
            foreach (var data in copies.Objects) shared.Create(data, ids.Contains(data.Id) ? Guid.NewGuid() : data.Id);
            shared.Connect();

            var builder = new MappingBuilder(space);
            foreach (var each in _file.Shared) builder.Targets.Add(each.Id, shared.Targets[each.Id]);
            foreach (var data in _file.Objects) builder.Create(data, data.Id);
            builder.Connect();

            return builder.Targets;
        }

        private IEnumerable<ProviderData> FindConflicts() => _file.Objects.Where(data =>
            _space.Find<IProvider>(data.Id) is { } present && !MappingFileWriter.Describe(present).HasContentsOf(data));

        // Applying --------------------
        /// <summary>
        /// Brings the objects in as it was chosen. Subscribers hear of it once, after everything is there. When it is
        /// not possible, the space stays as it is.
        /// </summary>
        /// <returns>The objects by the ids that they have in the file.</returns>
        public IReadOnlyDictionary<Guid, IProvider> Apply()
        {
            _space.ThrowIfDisposed();
            if (_isApplied) throw new InvalidOperationException("The file is in the space already.");
            CheckShared();

            var choices = Conflicts.ToDictionary(each => each.Loaded.Id, each => each.Choice);
            var conflicts = new HashSet<Guid>(FindConflicts().Select(each => each.Id));
            if (!conflicts.IsSubsetOf(choices.Keys))
                throw new InvalidOperationException("The space has changed since the file was read. Read it again.");

            var doubled = FindDoubled(id => conflicts.Contains(id) && choices[id] == MappingChoice.KeepBoth);
            bool IsTaken(Guid id) => conflicts.Contains(id) && choices[id] == MappingChoice.TakeLoaded;
            CheckLoops(doubled, IsTaken);

            _isApplied = true;
            var builder = new MappingBuilder(_space);
            _space.Changes.Together(() =>
            {
                foreach (var each in _file.Shared) builder.Targets.Add(each.Id, _space.Find<IProvider>(each.Id));
                foreach (var data in _file.Objects)
                {
                    var present = _space.Find<IProvider>(data.Id);
                    if (doubled.Contains(data.Id)) builder.Create(data, _space.Accept(null));
                    else if (present == null) builder.Create(data, data.Id);
                    else if (IsTaken(data.Id)) builder.Replace(present, data);
                    else builder.Targets.Add(data.Id, present);
                }

                builder.Connect();
            });

            return _file.Objects.ToDictionary(each => each.Id, each => builder.Targets[each.Id]);
        }

        // A group with the same contents still needs a second one when something in it is there twice from now on. It
        // would show what the present one has otherwise.
        private HashSet<Guid> FindDoubled(Func<Guid, bool> isChosen)
        {
            var doubled = new HashSet<Guid>(_file.Objects.Select(each => each.Id).Where(isChosen));
            var conflicts = new HashSet<Guid>(FindConflicts().Select(each => each.Id));
            var others = _file.Objects.Where(each =>
                _space.Find<IProvider>(each.Id) != null && !conflicts.Contains(each.Id)).ToList();
            while (others.RemoveAll(each => each.References.Any(doubled.Contains) && doubled.Add(each.Id)) > 0) { }

            return doubled;
        }

        // The file has no loop and the space has none, but both together can. Doubled objects are told apart from those
        // with the same id.
        private void CheckLoops(HashSet<Guid> doubled, Func<Guid, bool> isTaken)
        {
            var sources = _space.Providers.ToDictionary(
                each => (each.Id, IsDoubled: false),
                each => MappingFileWriter.Describe(each).References.Select(id => (id, IsDoubled: false)).ToArray());
            foreach (var data in _file.Objects)
            {
                if (_space.Find<IProvider>(data.Id) == null || doubled.Contains(data.Id) || isTaken(data.Id))
                {
                    sources[(data.Id, doubled.Contains(data.Id))] =
                        data.References.Select(id => (id, doubled.Contains(id))).ToArray();
                }
            }

            var isDone = new Dictionary<(Guid, bool), bool>();
            foreach (var each in sources.Keys) Visit(each);

            void Visit((Guid Id, bool) node)
            {
                if (isDone.TryGetValue(node, out var done))
                {
                    if (done) return;
                    throw new InvalidOperationException($"With these choices, {node.Id} would receive from itself.");
                }

                isDone[node] = false;
                foreach (var source in sources[node]) Visit(source);
                isDone[node] = true;
            }
        }
    }
}
