using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    // Reads the sentences of a text one after another, and stops at the first mistake.
    internal class Parser
    {
        // Internal --------------------
        // Text
        private Token Next => _tokens[_position];
        private readonly IReadOnlyList<Token> _tokens;
        private int _position;

        // Names
        private static readonly string[] _reservedNames = { "baseline", "baselines", "blueprints" };
        private static readonly string[] _signs = { "==", "!=", "<", "<=", ">", ">=" };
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
            public Token Token;
            public PointSet Points;
            public Condition Condition;
        }


        // Content --------------------
        // Text
        private Parser(string text) => _tokens = Token.Read(text);

        public static IReadOnlyList<MeshPlan> Read(string text)
        {
            var parser = new Parser(text);
            while (parser.Next.Kind != TokenKind.End) parser.ReadSentence();

            return parser._meshes;
        }

        private void ReadSentence()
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
            Add(name, ReadContent());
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
            var first = TakeLine();
            var mesh = new MeshPlan(section, first);

            if (TryTake(","))
            {
                var token = Next;
                var second = TakeLine();
                if (second.Name == first.Name) throw token.Fail("The two lines have to be different.");
                mesh = new MeshPlan(section, first, second);
                if (Next.Is(",")) throw Next.Fail("SHAPE takes one line or two.");
            }

            _meshes.Add(mesh);
            if (hasName) Add(name, mesh);
        }

        // DIVIDE --------------------
        private void ReadDivide()
        {
            var mesh = TakeNamed<MeshPlan>();
            var sides = new List<int>();
            Take("FROM");
            TakeSide();
            if (TryTake(",")) TakeSide();

            var chosen = sides.Count == 1
                ? ReadWhere(choice => FindSide(mesh, choice) == sides[0])
                : Array.Empty<Condition>();
            if (sides.Count == 2 && Next.Is("WHERE"))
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
            if (!mesh.IsLattice) throw token.Fail("DROP needs a mesh that is made from two lines.");

            var choices = ReadChoices();
            if (!choices.Any(choice => choice.Condition is RangeCondition))
                throw token.Fail("DROP has no range. Say with BETWEEN how far it goes.");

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
            foreach (var choice in choices)
                if (choice.Condition is not RangeCondition)
                    throw choice.Token.Fail("FILL needs a range. Say with BETWEEN how far it goes.");

            Take("FROM");
            var token = Next;
            var mesh = TakeNamed<MeshPlan>();
            if (!mesh.IsLattice) throw token.Fail("FILL needs a mesh that is made from two lines.");

            var ranges = choices.Select(choice => (TakeSide(mesh, choice), (RangeCondition)choice.Condition)).ToArray();
            var isWhole = !TryTake("EACH") && TryTake("WHOLE");
            mesh.Fills.Add(new FillPlan(rule, ranges, isWhole));
        }

        // Conditions --------------------
        private Condition[] ReadWhere(Func<Choice, bool> isAllowed)
        {
            if (!TryTake("WHERE")) return Array.Empty<Condition>();
            var choices = ReadChoices();

            foreach (var choice in choices)
            {
                if (!isAllowed(choice))
                    throw choice.Token.Fail("WHERE can only ask about the points that it chooses from.");
                if (choice.Condition is RangeCondition) throw choice.Token.Fail("BETWEEN is only for DROP and FILL.");
            }

            return choices.Select(choice => choice.Condition).ToArray();
        }

        private Choice[] ReadChoices()
        {
            var choices = new List<Choice>();
            do choices.Add(new Choice { Token = Next, Points = TakeNamed<PointSet>(), Condition = ReadCondition() });
            while (TryTake("AND"));

            return choices.ToArray();
        }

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

            if (!_signs.Any(sign.Is))
            {
                throw sign.Fail(
                    $"Expected {(divisor == null ? "BETWEEN, % or " : "")}a comparison such as ==, not {sign}.");
            }

            _position++;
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
            var known = Next.Kind == TokenKind.Name && _named.TryGetValue(Next.Value, out var value) ? value : null;
            if (known is PointSet) return TakeNamed<PointSet>();

            var points = known is MeshPlan
                ? new PointSet { Mesh = TakeNamed<MeshPlan>() }
                : new PointSet { Line = TakeLine() };
            Take(".");
            TakeName("points");
            if (TryTakeAlias(out var name)) Add(name, points);

            return points;
        }

        // Names --------------------
        private void Add(Token name, object value) => _named.Add(name.Value, value);

        private bool TryTakeAlias(out Token name)
        {
            var hasName = TryTake("AS") || Next.Kind == TokenKind.Name;
            name = hasName ? TakeNewName() : default;

            return hasName;
        }

        private Token TakeNewName()
        {
            var token = Next;
            if (token.Kind != TokenKind.Name) throw token.Fail($"Expected a new name, not {token}.");
            if (_reservedNames.Contains(token.Value)) throw token.Fail($"{token} cannot be a new name.");
            if (_named.ContainsKey(token.Value)) throw token.Fail($"Something has the name {token} already.");
            _position++;

            return token;
        }

        private T TakeNamed<T>() where T : class
        {
            var token = Next;
            var expected = Describe(typeof(T));
            if (token.Kind != TokenKind.Name) throw token.Fail($"Expected the name of {expected}, not {token}.");
            if (!_named.TryGetValue(token.Value, out var value)) throw token.Fail($"Nothing has the name {token}.");
            if (value is not T named) throw token.Fail($"{token} is {Describe(value.GetType())}, not {expected}.");
            _position++;

            return named;
        }

        private string Describe(Type type) =>
            type == typeof(Section) ? "a section"
            : type == typeof(ModelName) ? "a model"
            : type == typeof(LineName) ? "a line"
            : type == typeof(RuleName) ? "a blueprint"
            : type == typeof(MeshPlan) ? "a mesh"
            : "a group of points";

        // Words --------------------
        private bool TryTake(string value)
        {
            var isNext = Next.Is(value);
            if (isNext) _position++;

            return isNext;
        }

        private void Take(string value)
        {
            if (!TryTake(value)) throw Next.Fail($"Expected '{value}', not {Next}.");
        }

        private bool TryTakeName(string name)
        {
            var isNext = Next.Kind == TokenKind.Name && Next.Value == name;
            if (isNext) _position++;

            return isNext;
        }

        private void TakeName(string name)
        {
            if (!TryTakeName(name)) throw Next.Fail($"Expected '{name}', not {Next}.");
        }

        private string TakeText(string expected)
        {
            var token = Next;
            if (token.Kind != TokenKind.Text) throw token.Fail($"Expected {expected} in quotes, not {token}.");
            if (string.IsNullOrWhiteSpace(token.Value)) throw token.Fail("There is nothing between the quotes.");
            _position++;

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

        // Numbers --------------------
        private Vector2 TakePosition()
        {
            Take("(");
            var x = TakeNumber();
            Take(",");
            var y = TakeNumber();
            Take(")");

            return new Vector2(x, y);
        }

        private float TakeNumber()
        {
            if (!Next.TryGetNumber(out var number)) throw Next.Fail($"Expected a number, not {Next}.");
            _position++;

            return number;
        }

        private int TakeWholeNumber()
        {
            if (!Next.TryGetWholeNumber(out var number))
                throw Next.Fail($"Expected a whole number that is not negative, not {Next}.");
            _position++;

            return number;
        }
    }
}
