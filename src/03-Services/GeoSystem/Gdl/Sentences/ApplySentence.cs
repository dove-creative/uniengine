using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // APPLY two TO a, b, for lines of a kind of the domain
    // Each of them gets the value as if it had been made with it, and stays where it is.
    internal class ApplySentence<TPosition> : GdlSentence<TPosition>
    {
        // Front
        public const string Word = "APPLY";

        // Internal
        private readonly GdlTerm _value;
        private readonly IReadOnlyList<GdlTerm> _lines;


        // Content
        public ApplySentence(SentenceToken token, GdlTerm value, IReadOnlyList<GdlTerm> lines) : base(token) =>
            (_value, _lines) = (value, lines);

        public override void Run(GdlChange<TPosition> change)
        {
            // Before any of them goes, so that names which share a line find it only once.
            var found = _lines.SelectMany(term => change.Find(term).Select(thing => (Term: term, Thing: thing)))
                .GroupBy(each => each.Thing).Select(each => each.First()).ToArray();

            foreach (var (term, thing) in found)
            {
                var line = thing as IReadOnlySegment<TPosition>;
                var kind = line == null ? null : change.Network.Space.FindLineKind(line);
                if (kind == null)
                {
                    var kinds = string.Join(" or ", change.Network.Space.LineKinds.Select(each => $"a {each.Name}"));
                    throw change.Fail(term, $"{term} has {change.Describe(new[] { thing })}, and only {kinds} is made "
                        + "WITH something.");
                }

                change.Replace(term, line, kind, change.FindValue(_value, kind.ValueKind));
            }
        }

        public override string Write(GdlSpace<TPosition> space) => $"{Word} {_value} TO {GdlText.Write(_lines)}";
    }
}
