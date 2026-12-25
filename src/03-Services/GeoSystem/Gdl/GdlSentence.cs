using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // A complete sentence. A text is read into sentences, and a click makes them without one.
    internal abstract class GdlSentence<TPosition>
    {
        // Front
        // Where it starts in the text.
        public SentenceToken Token { get; }


        // Content
        protected GdlSentence(SentenceToken token) => Token = token;

        public abstract void Run(GdlChange<TPosition> change);

        // Only for a sentence that has been run, because names can come from there.
        public abstract string Write(GdlSpace<TPosition> space);
    }
}
