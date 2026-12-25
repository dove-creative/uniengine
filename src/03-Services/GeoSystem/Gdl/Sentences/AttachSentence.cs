using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // DEFINE point p ON a AT 3 [FROM last] [SIDE 1]
    internal class AttachSentence<TPosition> : GdlSentence<TPosition>
    {
        // Front
        public INode<TPosition> Point { get; private set; }

        // Internal
        private readonly GdlTerm _line;
        private readonly Location _location;
        // Null for a point on the line.
        private readonly float? _side;
        private string _name;


        // Content
        public AttachSentence(
            SentenceToken token, string name, GdlTerm line, Location location, float? side = null) : base(token) =>
            (_name, _line, _location, _side) = (name, line, location, side);

        public override void Run(GdlChange<TPosition> change)
        {
            var line = change.FindLine(_line);
            if (line.Length <= 0f) throw change.Fail(_line, $"{_line} has no length.");
            if (!line.TryGetPosition(_location, out _))
                throw change.Fail($"{_line} is only {SentenceNumber.Write(line.Length)} long.");

            Point = change.AttachPoint(line, _location, _side);
            _name = change.SetName(_name, Point);
        }

        public override string Write(GdlSpace<TPosition> space) =>
            $"DEFINE point {_name} ON {_line} AT {SentenceNumber.Write(_location.Value)}"
            + (_location.IsForward ? "" : " FROM last")
            + (_side is { } side ? $" {GdlTerm.Side} {SentenceNumber.Write(side)}" : "");
    }
}
