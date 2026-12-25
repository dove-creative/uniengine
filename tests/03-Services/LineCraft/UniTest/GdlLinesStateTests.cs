using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using Segment = BlackThunder.GeoSystem.Geometry.Solid.Segment;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class GdlLinesStateTests
    {
        private static readonly string[] _actions =
        {
            "MovePoint", "MoveLine", "MoveByCode", "Attach", "Divide", "Split", "Rejoin", "Redraw", "Swap", "DropPoint",
            "DropAttached", "DropLine", "SingleDrop", "Mistake", "Undo",
        };


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomTexts(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => _actions, history =>
            {
                using var run = new Run(seed);
                run.Verify(history);
            }), seed);

        [Test]
        public void EveryActionInOrder()
        {
            using var run = new Run(5);
            run.Verify(_actions.SelectMany(action => new[] { "Attach", action, "Redraw", "Divide" }).ToArray());
        }


        // Both axes of a lattice are only names in an editor. Whatever the texts do with them, the lattice looks like
        // one that is made from the editor as it is now.
        private class Run : IDisposable
        {
            // Internal
            private static readonly string[] _names = { "a", "b" };
            private readonly GdlEditor<Vector3> _editor = new(new SolidGdlSpace());
            private readonly GdlLines _lines;
            private readonly Structure _structure;
            private readonly int _seed;
            private Random _random;


            // Content --------------------
            public Run(int seed)
            {
                _seed = seed;
                _editor.Run("DEFINE point o AS (0, 0, 0)");
                _editor.Run("DEFINE line a FROM o, (6, 0, 0) DEFINE line b FROM o, (0, 4, 0)");
                _lines = new GdlLines(_editor, _names);
                _structure = new Structure(new Model(), new SdlRule(@"
                    DEFINE s AS square(0.1) DEFINE a AS baselines['a'] DEFINE b AS baselines['b']
                    SHAPE s m FROM a, b DIVIDE m FROM a.points, b.points"), _lines);
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(_seed * 104729 + step * 7919 + history[step].Sum(letter => letter));
                    var reports = 0;
                    _structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);
                    Apply(history[step]);
                    _structure.Model.EventHub.Disconnect(this);

                    // Each action is one change. Earlier steps were compared when they were the last ones.
                    Assert.That(reports, Is.LessThanOrEqualTo(1), history[step]);
                    if (history[step] == "Mistake") Assert.That(reports, Is.Zero);
                    if (step == history.Length - 1) Compare();
                }
            }

            private void Compare()
            {
                // A line with an open end has no shape, and neither has a way over it.
                var ways = _names.Select(name => _editor.FindWay(name).Select(view => view.Source).ToArray()).ToArray();
                for (int i = 0; i < ways.Length; i++)
                {
                    var isOpen = ways[i].Any(each => each.From == null || each.To == null);
                    var length = isOpen ? 0f : ways[i].Sum(each => each.Length);
                    Assert.That(_lines[i].Line.Length, Is.EqualTo(length).Within(1e-3f), _names[i]);
                }

                if (ways.Any(way => way.Length == 0))
                {
                    Assert.That(_structure.Model.Elements.Where(element => element.Polys.Count > 0), Is.Empty);
                    return;
                }

                using var lines = new GdlLines(_editor, _names);
                using var expected = new Structure(new Model(), _structure.Blueprint.Rule, lines);
                foreach (var (axis, other) in _structure.Axes.Zip(expected.Axes))
                    Assert.That(Describe(axis), Is.EqualTo(Describe(other)));
                CheckLikeNew(_structure, expected);

                static (Vector3, Vector3, float, bool, PointOrigin)[] Describe(Line line) => line.Points.Select(point =>
                    (point.Position, point.Direction, point.Distance, point.IsCorner, point.Origin)).ToArray();
            }

            // Actions --------------------
            private void Apply(string action)
            {
                var (nodes, pins, lines) = (FindAll<Node>(), FindAll<ISegmentPin>(), FindAll<Segment>());
                var axis = Pick(_names);
                var way = _editor.FindWay(axis);

                if (action == "MovePoint" && nodes.Length > 0) Text($"MOVE {Pick(nodes)} TO {Place()}");
                else if (action == "MoveLine" && lines.Length > 0) Try($"MOVE {Pick(lines)} BY {Place()}");
                else if (action == "MoveByCode" && nodes.Length > 0) Get<Node>(Pick(nodes)).Position = Position();
                else if (action == "Attach" && pins.Length < 8 && lines.Length > 0)
                    Try($"DEFINE point {NewName()} ON {Pick(lines)} AT {_random.NextSingle() * 5f:0.######}");
                // Points at the same place would be told apart only by their order.
                else if (action == "Divide" && pins.Length < 8 && lines.Length > 0)
                {
                    var line = Pick(lines);
                    if (_editor.FindAttached(Get<Segment>(line)).Count == 0)
                        Try($"DEFINE points {NewName()} ON {line} INTO {_random.Next(2, 5)}");
                }
                else if (action is "Split" or "Rejoin" && pins.Length > 0)
                {
                    var pin = Pick(pins);
                    var line = lines.FirstOrDefault(each => Get<Segment>(each) == Get<ISegmentPin>(pin).AnchorSegment);
                    if (line == null) return;
                    var (front, back) = (NewName(), NewName());
                    Try($"SPLIT {line} AT {pin} INTO {front}, {back}"
                        + (action == "Split" ? "" : $" DEFINE {axis} AS {front}, {back} MOVE {pin} BY {Place()}"));
                }
                else if (action == "Redraw")
                {
                    var places = Enumerable.Range(0, _random.Next(2, 5)).Select(_ => Place());
                    Text($"DEFINE line {axis} FROM {string.Join(", ", places)}");
                }
                else if (action == "Swap") Try("DEFINE x AS a DEFINE a AS b DEFINE b AS x");
                else if (action == "DropPoint" && nodes.Length > 0) Text($"DROP {Pick(nodes)}");
                else if (action == "DropAttached" && pins.Length > 0) Text($"DROP {Pick(pins)}");
                else if (action == "DropLine" && way.Count > 0) Text($"DROP {axis}");
                else if (action == "SingleDrop" && lines.Length > 0)
                    Text($"SINGLE DROP {Pick(lines.Concat(nodes).ToArray())}");
                else if (action == "Mistake" && nodes.Length > 0)
                {
                    var text = $"MOVE {Pick(nodes)} BY (1, 1, 1) DROP {Pick(nodes)} DEFINE a AS o MOVE nobody";
                    Assert.Throws<GdlException>(() => _editor.Run(text + " BY (1, 1, 1)"));
                }
                else if (action == "Undo") _editor.Undo();
            }

            private void Text(string text) => _editor.Run(text);

            // Some lines are open or too short for what the text asks for.
            private void Try(string text)
            {
                try { _editor.Run(text); }
                catch (GdlException) { }
            }

            // Picking --------------------
            // Whatever has the name alone.
            private string[] FindAll<T>() => _editor.Names
                .Where(name => _editor.Find(name) is { Count: 1 } things && things[0] is T).ToArray();
            private T Get<T>(string name) => (T)_editor.Find(name).Single();
            private string Pick(IReadOnlyList<string> names) => names[_random.Next(names.Count)];

            private string NewName()
            {
                var (number, log) = (0, string.Join(" ", _editor.Sentences));
                while (log.Contains($"n{number}")) number++;
                return $"n{number}";
            }

            // Whole numbers also bring about straight, folded and parallel lines.
            private Vector3 Position() => _random.Next(3) == 0
                ? new Vector3(_random.Next(-3, 8), _random.Next(-3, 4), _random.Next(-3, 4))
                : new Vector3(_random.NextSingle(), _random.NextSingle(), _random.NextSingle()) * 8f;
            private string Place() => _editor.Space.Write(Position());

            public void Dispose()
            {
                _structure.Model.Dispose();
                _lines.Dispose();
                _editor.Dispose();
            }
        }
    }
}
