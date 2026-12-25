using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // Where a line goes: to points that are there, or to a place that gets a new one.
    internal class GdlEnd<TPosition>
    {
        // Front
        public SentenceToken Token { get; }
        // Null for a place.
        public GdlTerm Term { get; }
        public TPosition Place { get; }


        // Content
        public GdlEnd(GdlTerm term) => (Token, Term) = (term.Token, term);
        public GdlEnd(SentenceToken token, TPosition place) => (Token, Place) = (token, place);

        public string Write(GdlSpace<TPosition> space) => Term?.ToString() ?? space.Write(Place);
    }

    // DEFINE line a FROM p, (1, 2) [WITH quadratic((2, 3))]
    // DEFINE road a FROM p, (1, 2) WITH two, for a kind of the domain
    // More than two points make a line between each of them and the next one. The name means all of these.
    internal class LineSentence<TPosition> : GdlSentence<TPosition>
    {
        // Front
        public IReadOnlyList<IReadOnlySegment<TPosition>> Lines { get; private set; }

        // Internal
        private readonly IReadOnlyList<GdlEnd<TPosition>> _ends;
        // Null for straight lines.
        private readonly string _curve;
        private readonly IReadOnlyList<TPosition> _handles;
        // Null for an ordinary line.
        private readonly GdlLineKind<TPosition> _kind;
        private readonly GdlTerm _value;
        private string _name;


        // Content --------------------
        public LineSentence(
            SentenceToken token,
            string name,
            IReadOnlyList<GdlEnd<TPosition>> ends,
            string curve = null,
            IReadOnlyList<TPosition> handles = null) : base(token) =>
            (_name, _ends, _curve, _handles) = (name, ends, curve, handles);

        public LineSentence(
            SentenceToken token,
            string name,
            IReadOnlyList<GdlEnd<TPosition>> ends,
            GdlLineKind<TPosition> kind,
            GdlTerm value) : this(token, name, ends) => (_kind, _value) = (kind, value);

        public override void Run(GdlChange<TPosition> change)
        {
            var (points, made) = (new List<INode<TPosition>>(), new List<INode<TPosition>>());
            var value = _kind == null ? null : change.FindValue(_value, _kind.ValueKind);
            foreach (var end in _ends)
            {
                foreach (var point in FindPoints(change, end, made))
                {
                    if (points.Count > 0 && points[points.Count - 1] == point)
                        throw change.Fail(end.Token, "The line is at this point already.");
                    points.Add(point);
                }
            }

            if (points.Count < 2) throw change.Fail(_ends[0].Token, "A line needs two points or more.");
            if (_curve != null && points.Count > 2)
                throw change.Fail(_ends[0].Token, "A curve only goes from one point to another one.");

            Lines = points.Skip(1).Select((to, i) => change.CreateLine(points[i], to, _kind, value)).ToArray();
            if (_curve != null) Bend(change, Lines[0]);

            // The new points come after the line, so that they do not take the name that it is given.
            _name = change.SetNewName(_name, Lines);
            change.NameParts(made);
        }

        private static IEnumerable<INode<TPosition>> FindPoints(
            GdlChange<TPosition> change, GdlEnd<TPosition> end, List<INode<TPosition>> made)
        {
            if (end.Term == null)
            {
                made.Add(change.CreatePoint(new Detection<TPosition>(end.Place)));
                return made.Skip(made.Count - 1);
            }

            var things = change.Find(end.Term);
            return things.All(thing => thing is INode<TPosition>)
                ? things.Cast<INode<TPosition>>()
                : throw change.Fail(end.Token, $"{end.Term} is {change.Describe(things)}. A line only goes to points.");
        }

        private void Bend(GdlChange<TPosition> change, IReadOnlySegment<TPosition> line)
        {
            var shaped = line as IShapedSegment<TPosition> ?? throw change.Fail("This line cannot be curved.");
            var space = change.Network.Space;
            var entry = space.Curves[_curve].Shaper.CreateEntry();
            foreach (var handle in _handles) entry.Handles.Add(space.CreateHandle(handle));
            change.SetShape(shaped, entry);
        }

        public override string Write(GdlSpace<TPosition> space) =>
            $"DEFINE {_kind?.Name ?? "line"} {_name} FROM {string.Join(", ", _ends.Select(end => end.Write(space)))}"
            + (_kind != null ? $" WITH {_value}"
                : _curve == null ? "" : $" WITH {_curve}({string.Join(", ", _handles.Select(space.Write))})");
    }
}
