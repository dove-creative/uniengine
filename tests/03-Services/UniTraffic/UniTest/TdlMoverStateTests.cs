using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TdlFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic"), Category("NetworkManipulators")]
    public class TdlMoverStateTests
    {
        private static readonly string[] _actions =
        {
            "Press point", "Press point", "Press road", "Move", "Move", "Move", "Return", "Release", "Release",
            "Cancel", "Adding", "Road", "Road on", "Branch", "Split", "Shift", "Drop", "Part", "Undo",
        };


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomDrags(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => _actions.Distinct().ToArray(), history => new Run(seed).Verify(history)), seed);

        // Long enough that every action comes at every state, and that a drag ends in every way.
        [TestCase(0), TestCase(1), TestCase(2)]
        public void ManyDrags(int seed)
        {
            var random = new Random(seed);
            var run = new Run(seed);
            for (int step = 0; step < 1000; step++) run.Do(_actions[random.Next(_actions.Length)], step);
            Assert.That(run.Seen, Has.Count.EqualTo(3 * _actions.Distinct().Count()));
            Assert.That(run.Results, Is.EquivalentTo(Enum.GetValues(typeof(ManipulatorResult))));
        }


        // Another editor only gets the sentences and never sees a drag. Whenever nothing is dragged, the roads of both
        // are the same.
        private class Run
        {
            // Front
            public HashSet<(ManipulatorState, string)> Seen { get; } = new();
            public HashSet<ManipulatorResult> Results { get; } = new();

            // Internal --------------------
            private const int MaxRoads = 8;
            private const string Roads = "DEFINE road a FROM (-60, 0), (0, 0), (60, 0) WITH four "
                + "DEFINE road b FROM p2, (0, 60) WITH two, quadratic((8, 30))";
            private readonly TdlEditor _editor = CreateEditor(Roads);
            private readonly TdlEditor _other = CreateEditor(Roads);
            private readonly TdlMover _hand;
            private readonly int _seed;
            private Random _random;
            // How far everything went that is dragged, since the drag or the last text has begun.
            private Vector2 _way;
            // Off for the steps that a shorter history has checked already.
            private bool _isChecking = true;


            // Content --------------------
            public Run(int seed)
            {
                (_seed, _hand) = (seed, new TdlMover(_editor) { DragDistance = 0.5f });
                // The other one also runs what is only tried.
                _editor.HistoryLimit = _other.HistoryLimit = 2000;
                _editor.Changed += () => _way = default;
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _isChecking = step == history.Length - 1;
                    Do(history[step], step);
                }
            }

            public void Do(string action, int step)
            {
                _random = new Random(_seed * 104729 + step * 7919 + action.Sum(letter => letter));
                Seen.Add((_hand.State, action));
                Apply(action);

                Assert.That(_editor.Sentences, Is.EqualTo(_other.Sentences), action);
                if (_hand.State != ManipulatorState.Dragging) CheckRoads(action);
            }

            private void CheckRoads(string action)
            {
                if (_isChecking) Assert.That(Describe(_editor), Is.EqualTo(Describe(_other)), action);
            }

            // Actions --------------------
            private void Apply(string action)
            {
                var points = _editor.Names.Where(name => _editor.Find(name) is { Count: 1 } things && things[0] is Node)
                    .OrderBy(name => name).ToArray();
                var roads = _editor.Roads.Select(road => _editor.GetName(BrushHand.GetLine(road))).ToArray();
                var (point, road) = (Pick(points), Pick(roads));

                if (action == "Press point") Press(point);
                else if (action == "Press road") Press(road);
                else if (action == "Move") Move(_hand.Start + PickWay(_random.Next(2) == 0 ? 6 : 40));
                else if (action == "Return") Move(_hand.Start);
                else if (action == "Release") Release();
                else if (action == "Cancel") _hand.Cancel();
                else if (action == "Adding") _hand.IsAdding = !_hand.IsAdding;
                else if (action == "Undo") Undo();
                else if (action.StartsWith("Road") && roads.Length < MaxRoads)
                {
                    var start = action == "Road on" ? point : null;
                    Try($"DEFINE road {Pick(new[] { "a", "b", "c" })} FROM {start ?? Write(PickWay(80))}, "
                        + $"{Write(PickWay(80))} WITH {Pick(new[] { "two", "four", "one" })}"
                        + (_random.Next(2) == 0 ? "" : $", quadratic({Write(PickWay(60))})"));
                }
                else if (action == "Branch" && road != null && roads.Length < MaxRoads)
                    Try($"DEFINE point q ON {road} AT 0 FROM last SIDE 4.5 "
                        + $"DEFINE road d FROM q, {Write(PickWay(80))} WITH one");
                else if (action == "Split" && road != null)
                    Try($"DEFINE point s ON {road} AT {_random.Next(10, 50)} SPLIT {road} AT s");
                else if (action == "Shift" && point != null) Try($"MOVE {point} BY {Write(PickWay(8))}");
                else if (action == "Drop" && road != null)
                    Try($"{Pick(new[] { "DROP", "SINGLE DROP" })} {Pick(new[] { point, road })}");
                else if (action == "Part" && _editor.Junctions.Count > 0)
                    Try("SINGLE DROP " + string.Join(", ", _editor
                        .FindPoints(_editor.Junctions[_random.Next(_editor.Junctions.Count)]).Select(_editor.GetName)));
            }

            private T Pick<T>(T[] things) => things.Length == 0 ? default : things[_random.Next(things.Length)];
            private Vector2 PickWay(int reach) =>
                new(_random.Next(-reach, reach + 1), _random.Next(-reach, reach + 1));
            private static string Write(Vector2 place) => FormattableString.Invariant($"({place.X}, {place.Y})");

            // Both do the same with it, whether something is on its way or not.
            private void Try(string text)
            {
                var error = Run(_editor);
                Assert.That(Run(_other), Is.EqualTo(error), text);
                CheckRoads(text);

                string Run(TdlEditor editor)
                {
                    try { editor.Run(text); }
                    catch (GdlException exception) { return exception.Message; }
                    return null;
                }
            }

            private void Undo()
            {
                // The first text is the network itself.
                if (_editor.Sentences.Count <= 5) return;
                Assert.That(_editor.Undo(), Is.True);
                Assert.That(_other.Undo(), Is.True);
                CheckRoads("Undo");
            }

            // Gestures --------------------
            private void Press(string name)
            {
                if (name == null) return;
                if (_hand.State == ManipulatorState.Idle) _way = default;
                var thing = _editor.Find(name).Single();
                var detection = thing is Node node ? new Detection<Vector2>(node.Position, node)
                    : new Detection<Vector2>(((Segment)thing).From.Position, segment: (Segment)thing);
                var wasIdle = _hand.State == ManipulatorState.Idle;
                Assert.That(_hand.Press(detection.Position, detection), Is.EqualTo(wasIdle));
            }

            private void Move(Vector2 place)
            {
                var before = _hand.Held is Node { Position: var last } ? last : default;
                _hand.Move(place);
                if (_hand.State != ManipulatorState.Dragging) return;

                // It lies there as the sentence would put it, or where that was so the last time.
                var way = _hand.Position - _hand.Start;
                if (_hand.Dragged.Count == 1 && _hand.Dragged.First() is Node { IsLocked: false } point)
                {
                    Assert.That(point.Position, Is.EqualTo(_hand.Target));
                    CheckMove($"TO {Write(_hand.Origin + way)}", $"TO {Write(before)}", _hand.Origin + way);
                }
                else if (_hand.Dragged.Count > 0)
                {
                    way = new Vector2(MathF.Round(way.X, 4), MathF.Round(way.Y, 4));
                    CheckMove($"BY {Write(way)}", $"BY {Write(_way)}", _hand.Origin + way);
                    if (_hand.Target == _hand.Origin + way) _way = way;
                }
                else CheckRoads("Move");
            }

            private void CheckMove(string next, string last, Vector2 target)
            {
                if (!_isChecking) return;
                // A text can have taken some of them away.
                var names = string.Join(", ", _hand.Dragged.Select(_editor.GetName)
                    .Where(name => name != null && _editor.Find(name).Count > 0));
                var fits = TryMove(next, out var refusal);
                if (!_hand.IsFollowing)
                {
                    Assert.That(refusal, Does.Contain("only moves together"));
                    CheckRoads(next);
                    return;
                }

                Assert.That(_hand.Target == target, Is.EqualTo(fits), $"MOVE {names} {next}: {refusal}");
                if (!fits) Assert.That(TryMove(last, out refusal), Is.True, refusal);
                Assert.That(Describe(_editor), Is.EqualTo(Describe(_other)), $"MOVE {names} {next}");
                Assert.That(_other.Undo(), Is.True);

                bool TryMove(string way, out string refusal)
                {
                    refusal = null;
                    try { _other.Run($"MOVE {names} {way}"); }
                    catch (GdlException error) { refusal = error.Message; }
                    return refusal == null;
                }
            }

            private void Release()
            {
                var (count, before) = (_editor.Sentences.Count, _isChecking ? Describe(_editor) : null);
                // A text that has come since the last Move has put it back.
                var isThere = _hand.IsFollowing;
                var result = _hand.Release();
                Results.Add(result);
                if (result != ManipulatorResult.Dragged) return;

                // The roads do not jump when they are let go.
                if (isThere && _isChecking) Assert.That(Describe(_editor), Is.EqualTo(before));
                _other.Run(string.Join("\n", _editor.Sentences.Skip(count)));
            }
        }
    }
}
