using System;
using System.Collections.Generic;
using System.IO;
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
    [TestFixture, Category("UniTraffic"), Category("TdlManipulator")]
    public class TdlManipulatorStateTests
    {
        private static readonly string[] _actions =
        {
            "Take Create", "Take Extend", "Take Move", "Cancel", "Click ground", "Click ground", "Click ground",
            "Click point", "Click road", "Click lane", "Click lane", "Press", "Press", "Drag", "Drag", "Release",
            "Undo", "Road", "Drop", "Drop",
        };


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomTools(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => _actions.Distinct().ToArray(), history => new Run(seed).Verify(history)), seed);

        // Long enough that every action comes at every state, and that a click ends in every way.
        [TestCase(0), TestCase(1), TestCase(2)]
        public void ManyTools(int seed)
        {
            var random = new Random(seed);
            var run = new Run(seed);
            for (int step = 0; step < 3000; step++) run.Do(Pick(), step);
            var states = new[]
            {
                (TdlTool.Idle, TdlStep.None), (TdlTool.Move, TdlStep.None), (TdlTool.Create, TdlStep.DrawSpine),
                (TdlTool.Extend, TdlStep.SelectLanes), (TdlTool.Extend, TdlStep.DrawSpine),
            };
            Assert.That(run.Seen, Is.EquivalentTo(states.SelectMany(state =>
                _actions.Distinct().Select(action => (state.Item1, state.Item2, action)))));
            Assert.That(run.Ways, Is.EquivalentTo(ReadWays()));

            // Often one that has not come at this state yet. Extend needs several clicks to get far, so it is mostly
            // not put away and what it goes on from stays.
            string Pick()
            {
                // Nothing more is drawn on full ground.
                if (run.IsFull && random.Next(2) == 0) return "Drop";
                var action = _actions[random.Next(_actions.Length)];
                if (random.Next(4) == 0 && _actions.FirstOrDefault(run.IsNew) is { } other) return other;
                var isEnd = action is "Cancel" or "Undo" or "Drop" || action.StartsWith("Take");
                return isEnd && run.IsExtending && random.Next(5) > 0 ? "Click lane"
                    : action == "Click ground" && random.Next(2) == 0 ? "Click road" : action;
            }
        }

        // The table in the document of TDL. A row has several results that lead to the same step.
        private static IEnumerable<(TdlTool, TdlStep, TdlClick, TdlStep)> ReadWays()
        {
            const string path = "docs/02. UniEngine/03-Services/UniTraffic/02. TDL.md";
            var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (!File.Exists(Path.Combine(folder.FullName, path))) folder = folder.Parent;

            return File.ReadAllLines(Path.Combine(folder.FullName, path))
                .SkipWhile(line => line != "| 도구 | 지금 | 누른 결과 | 다음 |").Skip(2).TakeWhile(line => line != "")
                .Select(line => line.Trim('|').Split('|').Select(cell => cell.Replace(" ", "")).ToArray())
                .SelectMany(cells => cells[2].Split(',').Select(click => (Enum.Parse<TdlTool>(cells[0]),
                    Enum.Parse<TdlStep>(cells[1]), Enum.Parse<TdlClick>(click), Enum.Parse<TdlStep>(cells[3]))));
        }


        // Another editor only gets the sentences. Whenever nothing is dragged, the roads of both are the same.
        private class Run
        {
            // Front
            public HashSet<(TdlTool, TdlStep, string)> Seen { get; } = new();
            // What a click at a step has led to.
            public HashSet<(TdlTool, TdlStep, TdlClick, TdlStep)> Ways { get; } = new();

            public bool IsExtending => _hand.Tool == TdlTool.Extend;
            public bool IsFull => _editor.Roads.Count >= MaxRoads;
            public bool IsNew(string action) => !Seen.Contains((_hand.Tool, _hand.Step, action));

            // Internal --------------------
            private const int MaxRoads = 8;
            private const string Roads = "DEFINE road a FROM (-60, 0), (0, 0), (60, 0) WITH four "
                + "DEFINE road b FROM p2, (0, 60) WITH two";
            private readonly TdlEditor _editor = CreateEditor(Roads);
            private readonly TdlEditor _other = CreateEditor(Roads);
            private readonly TdlManipulator _hand;
            private readonly int _count;
            private readonly int _seed;
            private Random _random;
            // Off for the steps that a shorter history has checked already.
            private bool _isChecking = true;


            // Content --------------------
            public Run(int seed)
            {
                (_seed, _count) = (seed, _editor.Sentences.Count);
                _hand = new TdlManipulator(_editor, BrushHand.TwoWay);
                _hand.Mover.DragDistance = 0.5f;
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
                Seen.Add((_hand.Tool, _hand.Step, action));
                var tool = Apply(action);

                Assert.That(_hand.Tool, Is.EqualTo(tool), action);
                CheckState(action);
                Follow();
                Assert.That(_editor.Sentences, Is.EqualTo(_other.Sentences), action);
                if (_isChecking && _hand.Mover.State != ManipulatorState.Dragging)
                    Assert.That(Describe(_editor), Is.EqualTo(Describe(_other)), action);
            }

            // Every action is one text at most, and one that is taken back is undone.
            private void Follow()
            {
                var count = _other.Sentences.Count;
                if (_editor.Sentences.Count < count) _other.Undo();
                else if (_editor.Sentences.Count > count)
                    _other.Run(string.Join("\n", _editor.Sentences.Skip(count)));
            }

            // What a tool waits for depends on whether there is something to go on from.
            private void CheckState(string action)
            {
                var (step, hasStart) = (_hand.Step, _hand.Next.HasValue);
                if (_hand.Tool == TdlTool.Create)
                    Assert.That((step, _hand.Lanes), Is.EqualTo((TdlStep.DrawSpine, (LanePick)null)), action);
                else if (_hand.Tool == TdlTool.Extend && step == TdlStep.DrawSpine)
                    Assert.That((hasStart, _hand.Lanes), Is.EqualTo((true, (LanePick)null)), action);
                else if (_hand.Tool == TdlTool.Extend)
                {
                    Assert.That(step, Is.EqualTo(TdlStep.SelectLanes), action);
                    // Nothing can branch off where a road has just branched off itself.
                    if (_hand.Lanes == null) Assert.That(hasStart, Is.False, action);
                }
                else Assert.That((step, hasStart, _hand.CanClick), Is.EqualTo((TdlStep.None, false, false)), action);

                if (_hand.Tool != TdlTool.Move)
                    Assert.That(_hand.Mover.State, Is.EqualTo(ManipulatorState.Idle), action);
            }

            // Actions --------------------
            // Returns the tool that there has to be then.
            private TdlTool Apply(string action)
            {
                var tool = _hand.Tool;
                var points = _editor.Names.Where(name => _editor.Find(name) is { Count: 1 } things && things[0] is Node)
                    .OrderBy(name => name).Select(name => (Node)_editor.Find(name)[0]).ToArray();
                var (point, road) = (Pick(points), Pick(_editor.Roads.ToArray()));

                if (action.StartsWith("Take"))
                {
                    tool = (TdlTool)Enum.Parse(typeof(TdlTool), action[5..]);
                    _hand.Take(tool);
                }
                else if (action == "Cancel")
                {
                    tool = TdlTool.Idle;
                    _hand.Cancel();
                }
                else if (action == "Click ground") Click(new Detection<Vector2>(PickWay(80)));
                else if (action == "Click point") Click(point == null
                    ? default : new Detection<Vector2>(point.Position, point));
                else if (action == "Click road") Click(road == null ? default : new Detection<Vector2>(
                    road.Spine.GetPosition((road.Spine.Length * (float)_random.NextDouble(), 1f)),
                    segment: BrushHand.GetLine(road)));
                else if (action == "Click lane") ClickLane(road);
                else if (action == "Press" && point != null)
                {
                    var isFree = tool == TdlTool.Move && _hand.Mover.State == ManipulatorState.Idle;
                    Assert.That(_hand.Press(point.Position, new Detection<Vector2>(point.Position, point)),
                        Is.EqualTo(isFree));
                }
                else if (action == "Drag") _hand.Drag(_hand.Mover.Start + PickWay(12));
                else if (action == "Release")
                {
                    var isHeld = _hand.Mover.State != ManipulatorState.Idle;
                    Assert.That(_hand.Release() != ManipulatorResult.None, Is.EqualTo(isHeld));
                }
                else if (action == "Undo" && _editor.Sentences.Count > _count) _editor.Undo();
                else if (action == "Road" && _editor.Roads.Count < MaxRoads)
                    Try($"DEFINE road {Pick(new[] { "a", "b", "c" })} FROM {Write(PickWay(80))}, "
                        + $"{Write(PickWay(80))} WITH {Pick(new[] { "two", "four", "one" })}");
                else if (action == "Drop" && road != null)
                    Try($"DROP {_editor.GetName(BrushHand.GetLine(road))}");

                return tool;
            }

            private T Pick<T>(T[] things) => things.Length == 0 ? default : things[_random.Next(things.Length)];
            private Vector2 PickWay(int reach) =>
                new(_random.Next(-reach, reach + 1), _random.Next(-reach, reach + 1));
            private static string Write(Vector2 place) => FormattableString.Invariant($"({place.X}, {place.Y})");

            private void Try(string text)
            {
                try { _editor.Run(text); }
                catch (GdlException) { }
            }

            // Clicks --------------------
            // Often the same road again, so that several of its lanes are selected.
            private void ClickLane(Avenue road)
            {
                if (_hand.Lanes != null && _random.Next(3) > 0) road = _hand.Lanes.Avenue;
                if (road == null) return;

                var along = _hand.Lanes?.Avenue == road ? _hand.Lanes.Along
                    : road.Spine.Length * _random.Next(5) / 4f;
                var lane = new LanePick(road, along, Pick(road.Lanes.ToArray()));
                Click(new Detection<Vector2>(lane.Position), lane);
            }

            private void Click(Detection<Vector2> detection, LanePick lane = null)
            {
                _hand.Point(detection, lane);
                if (IsFull && _hand.PointedLane == null) return;

                var (step, canClick, hadStart) = (_hand.Step, _hand.CanClick, _hand.Next.HasValue);
                var (isSelecting, hadLanes) = (_hand.PointedLane != null, _hand.Lanes != null);
                var isOnRoad = detection.Segment != null
                    || detection.Node != null && _editor.Roads.Select(BrushHand.GetLine)
                        .Any(line => line.From == detection.Node || line.To == detection.Node);
                var click = _hand.Click();
                if (step != TdlStep.None) Ways.Add((_hand.Tool, step, click, _hand.Step));

                var expected = !canClick ? step == TdlStep.None || !hadLanes && step == TdlStep.SelectLanes
                        ? TdlClick.None : TdlClick.Refused
                    : isSelecting ? TdlClick.Selected
                    : !hadStart ? TdlClick.Started
                    : isOnRoad ? TdlClick.Joined : TdlClick.Drawn;
                Assert.That(click, Is.EqualTo(expected));
                if (click == TdlClick.Joined) Assert.That(_hand.Next, Is.Null);
                else if (click is TdlClick.Started or TdlClick.Drawn && !isOnRoad)
                    Assert.That(_hand.Next?.Start, Is.EqualTo(detection.Position));
            }
        }
    }
}
