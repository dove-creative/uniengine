using System;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    /// <summary>
    /// Says why a text of GDL cannot be run, and where. Nothing that the text says has been done then.
    /// </summary>
    public class GdlException : SentenceException
    {
        internal GdlException(string message, int line, int column, Exception innerException = null)
            : base(message, line, column, innerException) { }
    }
}
