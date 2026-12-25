using System.Collections.Generic;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // DEFINE b AS p, q
    internal class NameSentence<TPosition> : GdlSentence<TPosition>
    {
        // Internal
        private readonly string _name;
        private readonly IReadOnlyList<GdlTerm> _things;


        // Content
        public NameSentence(SentenceToken token, string name, IReadOnlyList<GdlTerm> things) : base(token) =>
            (_name, _things) = (name, things);

        public override void Run(GdlChange<TPosition> change) => change.SetName(_name, change.Find(_things));

        public override string Write(GdlSpace<TPosition> space) => $"DEFINE {_name} AS {GdlText.Write(_things)}";
    }
}
