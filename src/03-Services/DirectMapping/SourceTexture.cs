using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The files of one texture, and the real size that one picture of it covers. It never opens the files.
    /// </summary>
    public class SourceTexture
    {
        // Front
        /// <summary>
        /// The path of the file for each role, such as color or normal. The application chooses the roles and reads the
        /// paths.
        /// </summary>
        public IReadOnlyDictionary<string, string> TypeTextures { get; }
        /// <summary>
        /// Width and height in units of length. A mesh whose UV is a real length divides it by this size. Models from
        /// files have a UV that already fits the picture, and do not need it.
        /// </summary>
        public Vector2 Size { get; }


        // Content
        public SourceTexture(IEnumerable<KeyValuePair<string, string>> typeTextures)
            : this(typeTextures, Vector2.One) { }
        public SourceTexture(IEnumerable<KeyValuePair<string, string>> typeTextures, Vector2 size)
        {
            if (typeTextures == null) throw new ArgumentNullException(nameof(typeTextures));
            if (!IsLength(size.X) || !IsLength(size.Y)) throw new ArgumentOutOfRangeException(nameof(size), size, null);

            var copy = typeTextures.ToDictionary(each => each.Key, each => each.Value);
            if (copy.Count == 0 || copy.Any(each => IsBlank(each.Key) || IsBlank(each.Value)))
                throw new ArgumentException("At least one role with a path is required.", nameof(typeTextures));

            (TypeTextures, Size) = (copy, size);

            bool IsLength(float value) => value > 0f && !float.IsInfinity(value);
            bool IsBlank(string text) => string.IsNullOrWhiteSpace(text);
        }
    }
}
