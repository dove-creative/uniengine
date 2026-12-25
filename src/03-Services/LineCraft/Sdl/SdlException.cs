using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// Says what is wrong with the text of an SdlRule, and where.
    /// </summary>
    public class SdlException : SentenceException
    {
        internal SdlException(string message, int line, int column) : base(message, line, column) { }
    }
}
