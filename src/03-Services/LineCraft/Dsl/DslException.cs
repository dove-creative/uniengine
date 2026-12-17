using System;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// Says what is wrong with the text of a DslRule or of DslLines, and where.
    /// </summary>
    public class DslException : Exception
    {
        /// <summary>
        /// Counts from 1, like the Column.
        /// </summary>
        public int Line { get; }
        public int Column { get; }

        internal DslException(string message, int line, int column)
            : base($"Line {line}, column {column}: {message}") => (Line, Column) = (line, column);
    }
}
