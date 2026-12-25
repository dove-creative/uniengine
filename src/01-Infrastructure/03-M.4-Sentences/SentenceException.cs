using System;

namespace BlackThunder.UniEngine.Sentences
{
    /// <summary>
    /// Says what is wrong with a text, and where.
    /// </summary>
    public class SentenceException : Exception
    {
        /// <summary>
        /// Counts from 1, like the Column. Both are 0 when a tool has made the sentence, and not a text.
        /// </summary>
        public int Line { get; }
        public int Column { get; }

        public SentenceException(string message, int line, int column, Exception innerException = null)
            : base(line > 0 ? $"Line {line}, column {column}: {message}" : message, innerException) =>
            (Line, Column) = (line, column);
    }
}
