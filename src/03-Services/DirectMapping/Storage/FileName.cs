using System;
using System.Linq;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The names of the files in a space, which are those on the disk without the extension.
    /// </summary>
    internal static class FileName
    {
        // Front
        public const string Extension = ".json";
        /// <summary>
        /// The file of the space itself. Its extension is one of its own, so that a program can be opened with it.
        /// </summary>
        public const string Space = "space";
        public const string SpaceExtension = ".dmap";
        /// <summary>
        /// Windows and macOS do not tell names apart by their case, so nobody does.
        /// </summary>
        public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;

        // Internal
        private const string Forbidden = "<>:\"/\\|?*";


        // Content
        /// <summary>
        /// Refuses names that some system cannot have, and those that would lead out of the folder.
        /// </summary>
        public static string Check(string name, string parameter)
        {
            if (name == null) throw new ArgumentNullException(parameter);
            if (string.IsNullOrWhiteSpace(name) || name.Any(each => char.IsControl(each) || Forbidden.Contains(each)))
                throw new ArgumentException($"A file cannot have the name '{name}'.", parameter);
            if (Comparer.Equals(name, Space))
                throw new ArgumentException($"'{name}' is the file of the space itself.", parameter);
            if (name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"'{name}' has to be without its extension.", parameter);

            return name;
        }
    }
}
