using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // DEFINE point p ON a AT 3 [FROM last]
    internal class AttachSentence<TPosition> : GdlSentence<TPosition>
    {
        // Front
        public INode<TPosition> Point { get; private set; }

        // Internal
        private readonly GdlTerm _line;
        private readonly Location _location;
        private string _name;


        // Content
        public AttachSentence(SentenceToken token, string name, GdlTerm line, Location location) : base(token) =>
            (_name, _line, _location) = (name, line, location);

        public override void Run(GdlChange<TPosition> change)
        {
            var line = change.FindLine(_line);
            if (line.Length <= 0f) throw change.Fail(_line, $"{_line} has no length.");
            if (!line.TryGetPosition(_location, out _))
                throw change.Fail($"{_line} is only {SentenceNumber.Write(line.Length)} long.");

            Point = change.AttachPoint(line, _location);
            _name = change.SetName(_name, Point);
        }

        public override string Write(GdlSpace<TPosition> space) =>
            $"DEFINE point {_name} ON {_line} AT {SentenceNumber.Write(_location.Value)}"
            + (_location.IsForward ? "" : " FROM last");
    }
}
