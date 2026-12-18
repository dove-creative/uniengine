using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.LineCraft
{
    // Reads the text of an SdlLines.
    internal class LineParser : SentenceReader
    {
        // Internal
        private readonly List<LinePlan> _lines = new();


        // Content --------------------
        // Text
        private LineParser(string text) : base(text) { }

        public static IReadOnlyList<LinePlan> Read(string text)
        {
            var parser = new LineParser(text);
            parser.ReadSentences();

            return parser._lines;
        }

        protected override void ReadSentence()
        {
            if (TryTake("DEFINE")) ReadDefine();
            else if (TryTake("LINE")) ReadLine();
            else if (TryTake("SPLIT")) ReadSplit();
            else if (TryTake("POINT")) ReadPoint();
            else throw Next.Fail($"A sentence starts with DEFINE, LINE, SPLIT or POINT, not with {Next}.");
        }

        protected override string Describe(Type type) => type == typeof(LinePlan) ? "a line" : "a place";

        // Sentences --------------------
        private void ReadDefine()
        {
            var name = TakeNewName();
            Take("AS");
            Add(name, new NodePlan(TakePosition()));
        }

        private void ReadLine()
        {
            var name = TakeNewName();
            Take("AS");
            var start = Next;
            var nodes = new List<NodePlan>();
            Take("[");
            do TakeNode();
            while (TryTake(","));
            Take("]");
            if (nodes.Count < 2) throw start.Fail("A line needs two places or more.");

            var line = new LinePlan(name.Value, nodes);
            _lines.Add(line);
            Add(name, line);

            void TakeNode()
            {
                var token = Next;
                if (!token.Is("(") && token.Kind != TokenKind.Name)
                    throw token.Fail($"Expected (x, y, z) or the name of a place, not {token}.");

                var node = token.Is("(") ? new NodePlan(TakePosition()) : TakeNamed<NodePlan>();
                var last = nodes.Count > 0 ? nodes[nodes.Count - 1] : null;
                if (last != null && Vector3.Distance(last.Position, node.Position) <= LinePath.MinGap)
                    throw token.Fail("The line is at this place already.");
                nodes.Add(node);
            }
        }

        private void ReadSplit()
        {
            var line = TakeNamed<LinePlan>();
            Take("INTO");
            var token = Next;
            var count = TakeWholeNumber();
            if (count == 0) throw token.Fail("A line has one part or more.");
            line.Splits.Add(count);
        }

        private void ReadPoint()
        {
            Take("ON");
            var line = TakeNamed<LinePlan>();
            Take("AT");
            var token = Next;
            var distance = TakeNumber();
            if (distance < 0f) throw token.Fail("The distance from an end of the line cannot be negative.");
            var isFromLast = TryTake("FROM");
            if (isFromLast) TakeName("last");
            line.Points.Add(new Location(distance, isForward: !isFromLast));
        }

        // Places --------------------
        private Vector3 TakePosition()
        {
            Take("(");
            var x = TakeNumber();
            Take(",");
            var y = TakeNumber();
            if (Next.Is(")")) throw Next.Fail("A place needs three numbers: (x, y, z).");
            Take(",");
            var z = TakeNumber();
            Take(")");

            return new Vector3(x, y, z);
        }
    }
}
