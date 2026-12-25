using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.LineCraft
{
    // Reads the text of an SdlRule. A name always means what it was given to last.
    internal class RuleParser : SentenceReader
    {
        // Internal
        private const string SayHowFar =
            "Say how far it goes with BETWEEN, or with < or <= as in 1 < x.index < 3 or 2 <= x.index.";
        private static readonly string[] _signs = { "=", "!=", "<", "<=", ">", ">=" };
        private static readonly SentenceLanguage _language = new(
            new[]
            {
                "DEFINE", "SHAPE", "DIVIDE", "PLACE", "FILL", "AS", "AT", "FROM", "WHERE", "DROP", "IS", "NOT", "AND",
                "BETWEEN", "EACH", "WHOLE",
            },
            new[] { "baseline", "baselines", "blueprints" },
            (message, line, column) => new SdlException(message, line, column));
        private readonly Dictionary<string, object> _named = new();
        private readonly List<MeshPlan> _meshes = new();

        private class ModelName
        {
            public string Path;
        }

        // The points of a line, or those of a mesh that is made along one.
        private class PointSet
        {
            public LineName Line;
            public MeshPlan Mesh;
        }

        // A condition with the points that it is about.
        private class Choice
        {
            public SentenceToken Token;
            public PointSet Points;
            public Condition Condition;
        }


        // Content --------------------
        // Text
        private RuleParser(string text) : base(text, _language) { }

        public static IReadOnlyList<MeshPlan> Read(string text)
        {
            var parser = new RuleParser(text);
            parser.ReadSentences();

            return parser._meshes;
        }

        protected override void ReadSentence()
        {
            if (TryTake("DEFINE")) ReadDefine();
            else if (TryTake("SHAPE")) ReadShape();
            else if (TryTake("DIVIDE")) ReadDivide();
            else if (TryTake("PLACE")) ReadPlace();
            else if (TryTake("FILL")) ReadFill();
            else throw Next.Fail($"A sentence starts with DEFINE, SHAPE, DIVIDE, PLACE or FILL, not with {Next}.");
        }

        // DEFINE --------------------
        private void ReadDefine()
        {
            var name = TakeNewName();
            Take("AS");
            _named[name.Value] = ReadContent();
        }

        private object ReadContent()
        {
            var token = Next;
            if (token.Is("[")) return ReadSection();
            if (token.Kind == TokenKind.Text) return new ModelName { Path = TakeText("a path") };
            if (TryTakeName("square")) return ReadSquare();
            if (TryTakeName("blueprints")) return new RuleName(token, TakeKey());
            if (TryReadLine(out var line)) return line;

            throw token.Fail(
                "Expected a list of points, square(...), a path in quotes, baselines['name'] or blueprints['name'], "
                + $"not {token}.");
        }

        private Section ReadSquare()
        {
            Take("(");
            var token = Next;
            var width = TakeNumber();
            if (width <= 0f) throw token.Fail("The side of a square has to be longer than 0.");
            Take(")");

            return Section.Rectangle(width, width);
        }

        private Section ReadSection()
        {
            var start = Next;
            var points = new List<Vector2>();
            Take("[");
            do points.Add(TakePosition());
            while (TryTake(","));
            Take("]");

            // The first point once more at the end closes the section.
            var isClosed = points.Count > 1 && points[0] == points[points.Count - 1];

            try
            {
                return isClosed
                    ? new Section(points.Take(points.Count - 1).ToArray())
                    : Section.Open(points.ToArray());
            }
            catch (ArgumentException)
            {
                throw start.Fail(isClosed
                    ? "The outline crosses itself or has no area."
                    : "An open section needs two points or more, and none of them twice in a row.");
            }
        }

        // SHAPE --------------------
        private void ReadShape()
        {
            var section = TakeNamed<Section>();
            var hasName = TryTakeAlias(out var name);
            Take("FROM");
            var lines = new List<LineName> { TakeLine() };

            while (Next.Is(","))
            {
                if (lines.Count == 3) throw Next.Fail("SHAPE takes three lines at most.");
                Take(",");
                var token = Next;
                var line = TakeLine();
                if (lines.Any(each => each.Name == line.Name)) throw token.Fail("The lines have to be different.");
                lines.Add(line);
            }

            var mesh = new MeshPlan(section, lines);
            _meshes.Add(mesh);
            if (hasName) _named[name.Value] = mesh;
        }

        // DIVIDE --------------------
        private void ReadDivide()
        {
            var mesh = TakeNamed<MeshPlan>();
            var sides = new List<int>();
            Take("FROM");
            do TakeSide();
            while (TryTake(","));

            var chosen = sides.Count == 1
                ? ReadWhere(choice => FindSide(mesh, choice) == sides[0])
                : Array.Empty<Condition>();
            if (sides.Count > 1 && Next.Is("WHERE"))
                throw Next.Fail("WHERE needs the points of one line. Write a DIVIDE for each line.");
            mesh.Divisions.Add(new Division(sides, chosen, ReadDrop(mesh)));

            void TakeSide()
            {
                var token = Next;
                var points = ReadPoints();
                var side = points.Line == null ? -1 : mesh.FindSide(points.Line);
                if (side < 0) throw token.Fail("Only the points of a line that the mesh is made from can divide it.");
                if (sides.Contains(side)) throw token.Fail("The points of this line are there already.");
                sides.Add(side);
            }
        }

        private IReadOnlyList<(int, Condition)> ReadDrop(MeshPlan mesh)
        {
            var token = Next;
            if (!TryTake("DROP")) return Array.Empty<(int, Condition)>();
            if (!mesh.IsLattice) throw token.Fail("DROP needs a mesh that is made from two or three lines.");

            var choices = ReadChoices();
            if (!choices.Any(choice => choice.Condition is RangeCondition))
                throw token.Fail("DROP has no range. " + SayHowFar);

            return choices.Select(choice => (TakeSide(mesh, choice), choice.Condition)).ToArray();
        }

        // PLACE --------------------
        private void ReadPlace()
        {
            var model = TakeNamed<ModelName>();
            Take("AT");
            var at = TakePosition();
            Take("FROM");

            var token = Next;
            var points = ReadPoints();
            if (points.Mesh == null) throw token.Fail("PLACE needs the points of a mesh, such as m.points.");
            if (points.Mesh.IsLattice) throw token.Fail("PLACE needs a mesh that is made from one line.");

            var chosen = ReadWhere(choice => choice.Points.Mesh == points.Mesh);
            points.Mesh.Props.Add(new PropPlan(model.Path, at, chosen));
        }

        // FILL --------------------
        private void ReadFill()
        {
            var rule = TakeNamed<RuleName>();
            var choices = TryTake("AT") ? ReadChoices() : Array.Empty<Choice>();
            Take("FROM");
            var token = Next;
            var mesh = TakeNamed<MeshPlan>();
            if (!mesh.IsLattice) throw token.Fail("FILL needs a mesh that is made from two or three lines.");

            var chosen = choices.Select(choice => (TakeSide(mesh, choice), choice.Condition)).ToArray();
            CheckFaces(mesh, choices);
            var isWhole = !TryTake("EACH") && TryTake("WHOLE");
            mesh.Fills.Add(new FillPlan(rule, chosen, isWhole));
        }

        // Everything but a range chooses a face of a box, which lies at one end of one line.
        private void CheckFaces(MeshPlan mesh, Choice[] choices)
        {
            var faces = choices.Where(choice => choice.Condition is not RangeCondition).ToArray();

            foreach (var choice in faces)
            {
                if (!mesh.IsBox) throw choice.Token.Fail("FILL needs a range. " + SayHowFar);
                if (!choice.Condition.HoldsForFace(false) && !choice.Condition.HoldsForFace(true))
                    throw choice.Token.Fail("FILL needs a range, or a face that is chosen with = first or = last.");
            }

            if (faces.Length == 0) return;
            var side = FindSide(mesh, faces[0]);
            var other = choices.FirstOrDefault(choice =>
                choice != faces[0] && (faces.Contains(choice) || FindSide(mesh, choice) == side));
            if (other != null) throw other.Token.Fail("This has no area on the chosen face. Write a FILL for each face.");
        }

        // Conditions --------------------
        private Condition[] ReadWhere(Func<Choice, bool> isAllowed)
        {
            if (!TryTake("WHERE")) return Array.Empty<Condition>();
            var choices = ReadChoices();

            var outside = choices.FirstOrDefault(choice => !isAllowed(choice));
            if (outside != null) throw outside.Token.Fail("WHERE can only ask about the points that it chooses from.");

            return choices.Select(choice => choice.Condition).ToArray();
        }

        private Choice[] ReadChoices()
        {
            var choices = new List<Choice>();
            do choices.Add(IsRangeNext() ? ReadRange() : ReadChoice());
            while (TryTake("AND"));

            return choices.ToArray();
        }

        private Choice ReadChoice() =>
            new() { Token = Next, Points = TakeNamed<PointSet>(), Condition = ReadCondition() };

        // A range can also be written with comparisons, such as 1 < x.index <= 3, or 2 <= x.index for the points up to
        // the last one. It starts with a number, where every other condition starts with the name of the points. Those
        // can be called first or last, too.
        private bool IsRangeNext() =>
            Next.Kind == TokenKind.Number
            || (Next.Kind == TokenKind.Name && (Next.Value is "first" or "last") && FindNamed() == null);

        private Choice ReadRange()
        {
            var from = TakeIndex();
            var includesFrom = TakeRangeSign();
            var choice = new Choice { Token = Next, Points = TakeNamed<PointSet>() };
            Take(".");
            TakeName("index");
            if (!IsRangeSignNext())
            {
                choice.Condition = new RangeCondition(from, includesFrom, PointIndex.Last, true);
                return choice;
            }

            var includesTo = TakeRangeSign();
            choice.Condition = new RangeCondition(from, includesFrom, TakeIndex(), includesTo);

            return choice;
        }

        // Nothing on the right side means the last point. Any other comparison there would go the wrong way.
        private bool IsRangeSignNext()
        {
            if (Next.Is("<") || Next.Is("<=")) return true;
            if (Next.Is("%") || Next.Is("==") || _signs.Any(Next.Is)) throw FailRangeSign();

            return false;
        }

        // A range goes from the smaller number to the larger one, like BETWEEN. Returns whether the end belongs to it.
        private bool TakeRangeSign()
        {
            if (TryTake("<=")) return true;
            if (TryTake("<")) return false;

            throw FailRangeSign();
        }

        private SentenceException FailRangeSign() =>
            Next.Fail($"A range goes up with < or <=, such as 1 < x.index <= 3 or 2 <= x.index, not {Next}.");

        private Condition ReadCondition()
        {
            if (TryTake("IS"))
            {
                var isStop = !TryTake("NOT");
                TakeName("stop");

                return new StopCondition(isStop);
            }

            Take(".");
            TakeName("index");

            if (TryTake("BETWEEN"))
            {
                var from = TakeIndex();
                Take("AND");

                return new RangeCondition(from, TakeIndex());
            }

            var divisor = TryTake("%") ? TakeDivisor() : (int?)null;
            var sign = Next;
            // Many other languages write it like this.
            if (sign.Is("==")) throw sign.Fail("Write = instead of ==.");

            if (!_signs.Any(sign.Is))
            {
                throw sign.Fail(
                    $"Expected {(divisor == null ? "BETWEEN, % or " : "")}a comparison such as =, not {sign}.");
            }

            Take();
            return new IndexCondition(divisor, sign.Value, TakeIndex());
        }

        private int TakeDivisor()
        {
            var token = Next;
            var divisor = TakeWholeNumber();

            return divisor > 0 ? divisor : throw token.Fail("Nothing can be divided by 0.");
        }

        private PointIndex TakeIndex()
        {
            if (TryTakeName("last")) return PointIndex.Last;
            return new PointIndex(TryTakeName("first") ? 0 : TakeWholeNumber());
        }

        private int FindSide(MeshPlan mesh, Choice choice) =>
            choice.Points.Line == null ? -1 : mesh.FindSide(choice.Points.Line);

        private int TakeSide(MeshPlan mesh, Choice choice)
        {
            var side = FindSide(mesh, choice);
            return side >= 0
                ? side
                : throw choice.Token.Fail($"The points {choice.Token} are not on a line that the mesh is made from.");
        }

        // Lines and points --------------------
        private LineName TakeLine() => TryReadLine(out var line) ? line : TakeNamed<LineName>();

        private bool TryReadLine(out LineName line)
        {
            var token = Next;
            line = TryTakeName("baseline") ? new LineName(token, null)
                : TryTakeName("baselines") ? new LineName(token, TakeKey())
                : null;

            return line != null;
        }

        // Either the points of a line or a mesh, which can get a name here, or the name that they got before.
        private PointSet ReadPoints()
        {
            var known = FindNamed();
            if (known is PointSet) return TakeNamed<PointSet>();

            var points = known is MeshPlan
                ? new PointSet { Mesh = TakeNamed<MeshPlan>() }
                : new PointSet { Line = TakeLine() };
            Take(".");
            TakeName("points");
            if (TryTakeAlias(out var name)) _named[name.Value] = points;

            return points;
        }

        // Names --------------------
        // What the next word is the name of, or nothing.
        private object FindNamed() =>
            Next.Kind == TokenKind.Name && _named.TryGetValue(Next.Value, out var value) ? value : null;

        private T TakeNamed<T>() where T : class
        {
            var token = Next;
            var expected = Describe(typeof(T));
            if (token.Kind != TokenKind.Name) throw token.Fail($"Expected the name of {expected}, not {token}.");
            var value = FindNamed() ?? throw token.Fail($"Nothing has the name {token}.");
            if (value is not T named) throw token.Fail($"{token} is {Describe(value.GetType())}, not {expected}.");
            Take();

            return named;
        }

        private bool TryTakeAlias(out SentenceToken name)
        {
            var hasName = TryTake("AS") || Next.Kind == TokenKind.Name;
            name = hasName ? TakeNewName() : default;

            return hasName;
        }

        // What a name stands for.
        private static string Describe(Type type) =>
            type == typeof(Section) ? "a section"
            : type == typeof(ModelName) ? "a model"
            : type == typeof(LineName) ? "a line"
            : type == typeof(RuleName) ? "a blueprint"
            : type == typeof(MeshPlan) ? "a mesh"
            : "a group of points";

        private string TakeText(string expected)
        {
            var token = Next;
            if (token.Kind != TokenKind.Text) throw token.Fail($"Expected {expected} in quotes, not {token}.");
            if (string.IsNullOrWhiteSpace(token.Value)) throw token.Fail("There is nothing between the quotes.");
            Take();

            return token.Value;
        }

        // The name in baselines['name'].
        private string TakeKey()
        {
            Take("[");
            var key = TakeText("a name");
            Take("]");

            return key;
        }

        // The place of a point on the paper that a section is drawn on.
        private Vector2 TakePosition()
        {
            Take("(");
            var x = TakeNumber();
            Take(",");
            var y = TakeNumber();
            Take(")");

            return new Vector2(x, y);
        }
    }
}
