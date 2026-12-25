using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // DEFINE template two AS (-1.5b, 1.5f) WIDTH 3
    // The kind belongs to the domain, and reads and writes what stands behind AS.
    internal class ValueSentence<TPosition> : GdlSentence<TPosition>
    {
        // Internal
        private readonly string _name;
        private readonly GdlValueKind _kind;
        private readonly object _value;


        // Content
        public ValueSentence(SentenceToken token, string name, GdlValueKind kind, object value) : base(token) =>
            (_name, _kind, _value) = (name, kind, value);

        public override void Run(GdlChange<TPosition> change) => change.SetName(_name, _value);

        public override string Write(GdlSpace<TPosition> space) =>
            $"DEFINE {_kind.Name} {_name} AS {_kind.Write(_value)}";
    }
}
