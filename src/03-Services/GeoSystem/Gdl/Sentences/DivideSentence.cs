using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // DEFINE points g ON a INTO 7
    // Attaches the points between equal parts. The parts stay equal when the line gets longer.
    internal class DivideSentence<TPosition> : GdlSentence<TPosition>
    {
        // Internal
        private readonly string _name;
        private readonly GdlTerm _line;
        private readonly int _count;


        // Content
        public DivideSentence(SentenceToken token, string name, GdlTerm line, int count) : base(token) =>
            (_name, _line, _count) = (name, line, count);

        public override void Run(GdlChange<TPosition> change)
        {
            var line = change.FindLine(_line);
            if (line.Length <= 0f) throw change.Fail(_line, $"{_line} has no length.");

            change.SetNewName(_name, Enumerable.Range(1, _count - 1)
                .Select(i => change.AttachPoint(line, new Location((float)i / _count, LocationKind.Rate))).ToArray());
        }

        public override string Write(GdlSpace<TPosition> space) => $"DEFINE points {_name} ON {_line} INTO {_count}";
    }
}
