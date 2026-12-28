using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // Reads a text into sentences. Only their form is checked here. What the names mean turns out when the sentences
    // are run, because a sentence can change it for the ones behind it.
    internal class GdlParser<TPosition> : SentenceReader
    {
        // Internal
        private const string Point = "point";
        private const string Points = "points";
        private const string Line = "line";
        private static readonly string[] _keywords =
        {
            "DEFINE", "MOVE", "SPLIT", "DROP", "SINGLE", "AS", "ON", "AT", "FROM", "WITH", "TO", "BY", "INTO",
        };
        private readonly GdlSpace<TPosition> _space;
        private readonly List<GdlSentence<TPosition>> _sentences = new();


        // Content --------------------
        // Text
        private GdlParser(string text, GdlSpace<TPosition> space) : base(text, space.Language) => _space = space;

        // Together with the words of the domain.
        public static SentenceLanguage CreateLanguage(GdlSpace<TPosition> space) => new(
            _keywords.Concat(space.ValueKinds.SelectMany(kind => kind.Keywords))
                .Concat(space.HasSides ? new[] { GdlTerm.Side } : Enumerable.Empty<string>())
                .Concat(CanApply(space) ? new[] { ApplySentence<TPosition>.Word } : Enumerable.Empty<string>()),
            new[] { GdlTerm.Selected },
            (message, line, column) => new GdlException(message, line, column));

        public static IReadOnlyList<GdlSentence<TPosition>> Read(string text, GdlSpace<TPosition> space)
        {
            var parser = new GdlParser<TPosition>(text, space);
            parser.ReadSentences();

            return parser._sentences;
        }

        // Whether there is anything that a line is made WITH.
        private static bool CanApply(GdlSpace<TPosition> space) => space.LineKinds.Count > 0 || space.Curves.Count > 0;

        protected override void ReadSentence()
        {
            var start = Next;
            var canApply = CanApply(_space);
            _sentences.Add(TryTake("DEFINE") ? ReadDefine(start)
                : TryTake("MOVE") ? ReadMove(start)
                : TryTake("SPLIT") ? ReadSplit(start)
                : TryTake("DROP") ? new DropSentence<TPosition>(start, ReadTerms(), false)
                : TryTake("SINGLE") ? ReadSingleDrop(start)
                : canApply && TryTake(ApplySentence<TPosition>.Word) ? ReadApply(start)
                : throw start.Fail($"A sentence starts with DEFINE, MOVE, SPLIT"
                    + $"{(canApply ? $", {ApplySentence<TPosition>.Word}" : "")} or [SINGLE] DROP, not with {start}."));
        }

        // DEFINE --------------------
        private GdlSentence<TPosition> ReadDefine(SentenceToken start)
        {
            // A kind stands in front of a name. Without one, the same word is the name.
            var hasKind = AfterNext.Kind == TokenKind.Name;
            if (!hasKind) return ReadName(start);

            var kind = Next;
            if (TryTakeName(Point)) return ReadPoint(start);
            if (TryTakeName(Points)) return ReadPoints(start);
            if (TryTakeName(Line)) return ReadLine(start);

            var valueKind = _space.ValueKinds.FirstOrDefault(each => each.Name == kind.Value);
            var lineKind = _space.LineKinds.FirstOrDefault(each => each.Name == kind.Value);
            if (valueKind != null) return ReadValue(start, valueKind);
            if (lineKind != null) return ReadLine(start, lineKind);

            var kinds = new[] { Points }.Concat(_space.ValueKinds.Select(each => $"a {each.Name}"))
                .Concat(_space.LineKinds.Select(each => $"a {each.Name}"));
            throw kind.Fail(
                $"There is no kind {kind}. A new thing is a {Point}, {string.Join(", ", kinds)} or a {Line}.");
        }

        private GdlSentence<TPosition> ReadValue(SentenceToken start, GdlValueKind kind)
        {
            Take();
            var name = TakeNewName();
            Take("AS");
            return new ValueSentence<TPosition>(start, name.Value, kind, kind.Read(this));
        }

        private GdlSentence<TPosition> ReadName(SentenceToken start)
        {
            var name = TakeNewName();
            if (Next.Is("ON") || (Next.Is("AS") && AfterNext.Is("(")))
                throw name.Fail($"A new point needs its kind in front of the name, as in DEFINE {Point} p AS (0, 0).");
            if (Next.Is("FROM"))
                throw name.Fail($"A new line needs its kind in front of the name, as in DEFINE {Line} a FROM p, q.");

            Take("AS");
            return new NameSentence<TPosition>(start, name.Value, ReadTerms());
        }

        private GdlSentence<TPosition> ReadPoint(SentenceToken start)
        {
            var name = TakeNewName();
            if (!TryTake("ON"))
            {
                Take("AS");
                return new PointSentence<TPosition>(start, name.Value, new Detection<TPosition>(ReadPosition()));
            }

            var line = ReadTerm();
            Take("AT");
            var place = Next;
            var distance = TakeNumber();
            if (distance < 0f) throw place.Fail("The distance from an end of the line cannot be negative.");
            var isFromLast = TryTake("FROM");
            if (isFromLast) TakeName("last");
            var side = _space.HasSides && TryTake(GdlTerm.Side) ? TakeNumber() : (float?)null;

            return new AttachSentence<TPosition>(
                start, name.Value, line, new Location(distance, isForward: !isFromLast), side);
        }

        private GdlSentence<TPosition> ReadPoints(SentenceToken start)
        {
            var name = TakeNewName();
            if (Next.Is("AS")) throw Next.Fail($"A {Point} is made one by one, as in DEFINE {Point} p AS (0, 0).");
            Take("ON");
            var line = ReadTerm();
            Take("INTO");
            var place = Next;
            var count = TakeWholeNumber();
            if (count < 2) throw place.Fail("There are only points between two parts or more.");

            return new DivideSentence<TPosition>(start, name.Value, line, count);
        }

        private GdlSentence<TPosition> ReadLine(SentenceToken start, GdlLineKind<TPosition> kind)
        {
            Take();
            var name = TakeNewName();
            var ends = ReadEnds(kind.Name);
            if (!TryTake("WITH"))
                throw Next.Fail($"A {kind.Name} is made WITH a {kind.ValueKind.Name}, "
                    + $"as in DEFINE {kind.Name} a FROM p, q WITH {kind.ValueKind.Name[0]}.");

            var value = ReadTerm();
            return new LineSentence<TPosition>(
                start, name.Value, ends, kind, value, TryTake(",") ? ReadCurve() : null);
        }

        private IReadOnlyList<GdlEnd<TPosition>> ReadEnds(string kind)
        {
            if (Next.Is("AS")) throw Next.Fail($"A {kind} is made FROM its points, as in DEFINE {kind} a FROM p, q.");
            Take("FROM");
            var ends = new List<GdlEnd<TPosition>>();
            do
            {
                var token = Next;
                ends.Add(token.Is("(") ? new GdlEnd<TPosition>(token, ReadPosition()) : new(ReadTerm()));
            }
            while (TryTake(","));

            return ends;
        }

        private GdlSentence<TPosition> ReadLine(SentenceToken start)
        {
            var name = TakeNewName();
            var ends = ReadEnds(Line);
            return new LineSentence<TPosition>(start, name.Value, ends, TryTake("WITH") ? ReadCurve() : null);
        }

        private GdlCurve<TPosition> ReadCurve()
        {
            var curve = Next;
            var known = _space.Curves.TryGetValue(curve.Value, out var found) && curve.Kind == TokenKind.Name;
            if (!known)
            {
                throw curve.Fail(_space.Curves.Count == 0 ? "Every line is straight in this space."
                    : $"There is no curve {curve}, but {string.Join(" and ", _space.Curves.Keys)}.");
            }

            Take();
            var handles = new List<TPosition>();
            Take("(");
            do handles.Add(ReadPosition());
            while (TryTake(","));
            Take(")");
            if (handles.Count != found.HandleCount)
                throw curve.Fail($"{curve} needs {found.HandleCount} places, not {handles.Count}.");

            return new GdlCurve<TPosition>(curve.Value, handles);
        }

        // Editing --------------------
        private GdlSentence<TPosition> ReadMove(SentenceToken start)
        {
            var things = ReadTerms();
            var isBy = TryTake("BY");
            if (!isBy && !TryTake("TO")) throw Next.Fail($"Expected TO or BY, not {Next}.");

            return new MoveSentence<TPosition>(start, things, isBy, ReadPosition());
        }

        private GdlSentence<TPosition> ReadSplit(SentenceToken start)
        {
            var line = ReadTerm();
            Take("AT");
            var point = ReadTerm();
            if (!TryTake("INTO")) return new SplitSentence<TPosition>(start, line, point);

            var front = TakeNewName();
            Take(",");
            return new SplitSentence<TPosition>(start, line, point, front.Value, TakeNewName().Value);
        }

        private GdlSentence<TPosition> ReadSingleDrop(SentenceToken start)
        {
            Take("DROP");
            return new DropSentence<TPosition>(start, ReadTerms(), true);
        }

        private GdlSentence<TPosition> ReadApply(SentenceToken start)
        {
            // A value can have the same name as a curve.
            if (AfterNext.Is("(") || _space.LineKinds.Count == 0)
            {
                var curve = ReadCurve();
                Take("TO");
                return new BendSentence<TPosition>(start, curve, ReadTerm());
            }

            var value = ReadTerm();
            Take("TO");
            return new ApplySentence<TPosition>(start, value, ReadTerms());
        }

        // Things --------------------
        private IReadOnlyList<GdlTerm> ReadTerms()
        {
            var terms = new List<GdlTerm>();
            do terms.Add(ReadTerm());
            while (TryTake(","));

            return terms;
        }

        // A name or selected, and a part of the line that it stands for.
        private GdlTerm ReadTerm()
        {
            var name = Next;
            if (name.Kind != TokenKind.Name) throw name.Fail($"Expected a name, not {name}.");
            Take();
            if (!TryTake(".")) return new GdlTerm(name, name.Value);

            var part = Next;
            if (TryTakeName(GdlTerm.From) || TryTakeName(GdlTerm.To)) return new GdlTerm(name, name.Value, part.Value);
            if (!TryTakeName(GdlTerm.Handles))
                throw part.Fail($"A line has {GdlTerm.From}, {GdlTerm.To} and {GdlTerm.Handles}[0], but no {part}.");

            Take("[");
            var index = TakeWholeNumber();
            Take("]");
            return new GdlTerm(name, name.Value, part.Value, index);
        }

        private TPosition ReadPosition()
        {
            Take("(");
            var numbers = new List<float> { TakeNumber() };
            while (numbers.Count < _space.Dimension)
            {
                if (Next.Is(")")) throw Next.Fail($"A place needs {_space.Dimension} numbers here.");
                Take(",");
                numbers.Add(TakeNumber());
            }

            Take(")");
            return _space.CreatePosition(numbers);
        }
    }
}
