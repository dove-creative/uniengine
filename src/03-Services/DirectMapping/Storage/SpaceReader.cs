using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The texts of all files of a space, from which it can be made as often as needed. Everything that is wrong with
    /// them is an ArgumentException for the parameter files.
    /// </summary>
    internal class SpaceReader
    {
        // Internal
        private const string Parameter = "files";
        private readonly SpaceFile _space = new();
        private readonly List<(string Name, MappingFile File)> _files = new();


        // Content
        /// <param name="texts">The names without their extensions, and what the files have.</param>
        /// <param name="copies">
        /// Files that get new ids for those that others have already. They are read after the others.
        /// </param>
        public SpaceReader(IEnumerable<KeyValuePair<string, string>> texts, IEnumerable<string> copies)
        {
            if (texts == null) throw new ArgumentNullException(Parameter);

            var renewed = new HashSet<string>(copies ?? Enumerable.Empty<string>(), FileName.Comparer);
            var names = new HashSet<string>(FileName.Comparer);
            foreach (var (name, text) in texts.Select(each => (each.Key, each.Value)))
            {
                if (name == null || text == null) throw new ArgumentException("A file has no name or text.", Parameter);
                if (!names.Add(name)) throw new ArgumentException($"The file '{name}' is there twice.", Parameter);

                if (FileName.Comparer.Equals(name, FileName.Space))
                    _space = Guard(name, () => MappingJson.ReadSpace(text));
                else
                    _files.Add((FileName.Check(name, Parameter), Guard(name, () => MappingJson.Read(text))));
            }

            _files = _files.OrderBy(each => renewed.Contains(each.Name)).ToList();
            var owners = new Dictionary<Guid, string>();
            foreach (var (name, file) in _files)
                foreach (var each in file.Objects)
                    if (!owners.TryAdd(each.Id, name) && !renewed.Contains(name))
                        throw new SameIdException(each.Id, owners[each.Id], name, Parameter);
        }

        /// <summary>
        /// Makes all of it in a space that has nothing yet.
        /// </summary>
        public void Fill(DirectMappingSpace space)
        {
            Guard(FileName.Space, () => (space.Assets, space.Editor) = (_space.Assets, _space.Editor));

            // All objects are there before the first connection, so the order of the files does not matter.
            var builders = new List<(string Name, MappingBuilder Builder)>();
            foreach (var (name, file) in _files)
            {
                space.AddFile(name);
                var builder = new MappingBuilder(space, name);
                builders.Add((name, builder));

                Guard(name, () =>
                {
                    foreach (var data in file.Objects)
                        builder.Create(data, space.Has(data.Id) ? space.Accept(null) : data.Id);
                });
            }

            foreach (var (name, builder) in builders) Guard(name, builder.Connect);
        }

        // Tells which file it was.
        private void Guard(string name, Action read) => Guard(name, () =>
        {
            read();
            return true;
        });

        private T Guard<T>(string name, Func<T> read)
        {
            try
            {
                return read();
            }
            catch (Exception error) when (error is JsonException or ArgumentException)
            {
                throw new ArgumentException($"The file '{name}' is broken. {error.Message}", Parameter, error);
            }
        }
    }
}
