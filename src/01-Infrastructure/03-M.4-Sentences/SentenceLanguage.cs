using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Sentences
{
    /// <summary>
    /// What the reader has to know about a language: its words, and what it throws for a mistake.
    /// </summary>
    public class SentenceLanguage
    {
        // Front
        /// <summary>
        /// The words that make up the sentences, in capital letters. None of them can be a name.
        /// </summary>
        public IReadOnlyCollection<string> Keywords => _keywords;
        /// <summary>
        /// Names that mean something in every text, so that nothing else can get them.
        /// </summary>
        public IReadOnlyCollection<string> ReservedNames => _reservedNames;

        // Internal
        private readonly HashSet<string> _keywords;
        private readonly HashSet<string> _reservedNames;
        private readonly Func<string, int, int, SentenceException> _createException;


        // Content
        /// <param name="keywords">The words that make up the sentences.</param>
        /// <param name="reservedNames">The names that nothing else can get.</param>
        /// <param name="createException">Makes the exception for a mistake from a message, a line and a column.</param>
        public SentenceLanguage(
            IEnumerable<string> keywords,
            IEnumerable<string> reservedNames,
            Func<string, int, int, SentenceException> createException)
        {
            _keywords = new HashSet<string>(keywords ?? throw new ArgumentNullException(nameof(keywords)));
            _reservedNames = new HashSet<string>(
                reservedNames ?? throw new ArgumentNullException(nameof(reservedNames)));
            _createException = createException ?? throw new ArgumentNullException(nameof(createException));
        }

        internal bool IsKeyword(string word) => _keywords.Contains(word);
        internal bool IsReserved(string name) => _reservedNames.Contains(name);

        internal SentenceException CreateException(string message, int line, int column) =>
            _createException(message, line, column);
    }
}
