using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    /// <summary>
    /// A kind of value that a domain adds to GDL, such as the template of a road. DEFINE template two AS ... gives one
    /// a name, and lines of the domain are made WITH it. A value never changes and is no part of the network, so it
    /// can neither move nor be dropped.
    /// </summary>
    public abstract class GdlValueKind
    {
        // Front
        /// <summary>
        /// The word behind DEFINE, in small letters. Its first one begins the names that values get by themselves.
        /// </summary>
        public string Name { get; }
        /// <summary>
        /// The words in capital letters that are only needed to write such a value.
        /// </summary>
        public virtual IReadOnlyCollection<string> Keywords => Array.Empty<string>();


        // Content
        protected GdlValueKind(string name) => Name = name ?? throw new ArgumentNullException(nameof(name));

        public abstract bool Includes(object thing);

        /// <summary>
        /// Takes the words behind AS, and none that belong to the next sentence.
        /// </summary>
        public abstract object Read(SentenceReader reader);

        /// <summary>
        /// Writes what stands behind AS, so that reading it gives an equal value.
        /// </summary>
        public abstract string Write(object value);
    }
}
