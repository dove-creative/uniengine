using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The folder of a space on the disk. It never overwrites or deletes what it has not read or written itself.
    /// </summary>
    internal class MappingFolder
    {
        // Front
        public string FullPath { get; }

        // Internal
        // What the files had when they were read or written here for the last time.
        private Dictionary<string, string> _known = new(FileName.Comparer);


        // Content
        public MappingFolder(string path)
        {
            var full = Path.GetFullPath(path);
            var isRoot = full == Path.GetPathRoot(full);
            FullPath = isRoot ? full : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        /// <summary>
        /// The texts of all its files by their names.
        /// </summary>
        public IReadOnlyDictionary<string, string> Read()
        {
            var files = FindFiles().ToArray();
            var taken = files.FirstOrDefault(path => IsSpace(path) && HasExtension(path, FileName.Extension));
            if (taken != null)
            {
                throw new ArgumentException(
                    $"'{taken}' has the name of the file of the space, which is {DirectMappingSpace.SpaceFile}.",
                    "folder");
            }

            return _known = files.ToDictionary(Path.GetFileNameWithoutExtension, File.ReadAllText, FileName.Comparer);
        }

        /// <summary>
        /// Makes the folder have these files. It checks all of them before it changes the first.
        /// </summary>
        public void Write(IReadOnlyDictionary<string, string> texts)
        {
            Directory.CreateDirectory(FullPath);
            if (_known.Count == 0 && FindFiles().Any())
                throw new IOException($"The folder '{FullPath}' has files already that are not from this space.");

            var changed = texts.Where(each => !IsThere(each.Key, each.Value)).ToArray();
            var gone = _known.Keys.Where(name => !texts.ContainsKey(name) && !IsThere(name, null)).ToArray();
            // Names that only changed their case are the same file on some disks, which would keep the old spelling.
            var respelled = _known.Keys
                .Select(old => (Old: old, New: texts.Keys.FirstOrDefault(name => FileName.Comparer.Equals(name, old))))
                .Where(each => each.New != null && each.New != each.Old && File.Exists(GetPath(each.Old)))
                .ToArray();

            // A program that ends in between leaves the old files or the new ones, but none that is cut off.
            var drafts = changed.Select(each => GetPath(each.Key))
                .Select(path => (Draft: path + ".tmp", Target: path)).ToArray();
            try
            {
                for (int i = 0; i < changed.Length; i++) File.WriteAllText(drafts[i].Draft, changed[i].Value);
                foreach (var (old, name) in respelled) File.Move(GetPath(old), GetPath(name));

                for (int i = 0; i < changed.Length; i++)
                {
                    var (draft, target) = drafts[i];
                    if (File.Exists(target)) File.Replace(draft, target, null);
                    else File.Move(draft, target);

                    // When a later one fails, this one is still known as its own.
                    _known[changed[i].Key] = changed[i].Value;
                }

                foreach (var name in gone) File.Delete(GetPath(name));
            }
            finally
            {
                foreach (var (draft, _) in drafts) File.Delete(draft);
            }

            _known = texts.ToDictionary(each => each.Key, each => each.Value, FileName.Comparer);
        }

        // Whether a file is as wanted already, where null stands for none.
        private bool IsThere(string name, string text)
        {
            var path = GetPath(name);
            var present = File.Exists(path) ? File.ReadAllText(path) : null;
            if (present == text) return true;
            if (present == null || _known.TryGetValue(name, out var known) && present == known) return false;

            throw new IOException($"Another program has changed '{path}' since the space was read.");
        }

        private IEnumerable<string> FindFiles() => Directory.EnumerateFiles(FullPath)
            .Where(path => HasExtension(path, FileName.Extension)
                || IsSpace(path) && HasExtension(path, FileName.SpaceExtension))
            .OrderBy(path => path, StringComparer.Ordinal);

        private bool IsSpace(string path) =>
            FileName.Comparer.Equals(Path.GetFileNameWithoutExtension(path), FileName.Space);
        private bool HasExtension(string path, string extension) =>
            extension.Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase);

        private string GetPath(string name) =>
            Path.Combine(FullPath, name + (IsSpace(name) ? FileName.SpaceExtension : FileName.Extension));
    }
}
