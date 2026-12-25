using System;

namespace BlackThunder.UniEngine.Sentences
{
    /// <summary>
    /// Says what is wrong with a text, and where.
    /// </summary>
    public class SentenceException : Exception
    {
        /// <summary>
        /// Counts from 1, like the Column.
        /// </summary>
        public int Line { get; }
        public int Column { get; }

        public SentenceException(string message, int line, int column, Exception innerException = null)
            : base($"Line {line}, column {column}: {message}", innerException) => (Line, Column) = (line, column);
    }
}
