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
            "Cancel", "Click ground", "Click ground", "Click point", "Click road", "Click lane", "Click lane",
            "Click new lane", "Click shoulder", "Delete ground", "Delete point", "Delete road", "Delete lane",
            "Delete new lane", "Delete shoulder", "Close lane", "Close point", "Close road",
            "Press ground", "Press point", "Press road", "Press lane",
            "Press new lane", "Press shoulder", "Drag", "Drag", "Release", "Release", "Undo", "Road", "Drop", "Drop",
        };


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomGestures(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => _actions.Distinct().ToArray(), history => new Run(seed).Verify(history)), seed);

        // Long enough that every action comes at every state, and that every gesture ends in every way.
        [TestCase(0), TestCase(1), TestCase(2)]
        public void ManyGestures(int seed)
        {
            var random = new Random(seed);
            var run = new Run(seed);
            run.VisitRarePlaces();
            for (int step = 0; step < 6000; step++) run.Do(Pick(), step);
            var states = new[]
            {
                TdlStep.Select, TdlStep.SelectLanes, TdlStep.DrawSpine, TdlStep.ModifyShoulder, TdlStep.Move,
            };
            Assert.That(run.Seen, Is.EquivalentTo(
                states.SelectMany(state => _actions.Distinct().Select(action => (state, action)))));
            Assert.That(run.Ways, Is.EquivalentTo(ReadWays()));

            // Often one that has not come at this state yet. Several clicks are needed to get far, so mostly nothing is
            // canceled, and what a road goes on from stays.
            string Pick()
            {
                // Nothing more is drawn on full ground.
                if (run.IsFull && random.Next(2) == 0) return "Drop";
                var action = _actions[random.Next(_actions.Length)];
                if (random.Next(4) == 0 && _actions.FirstOrDefault(run.IsNew) is { } other) return other;
                var isEnd = action is "Cancel" or "Undo" or "Drop";
                return isEnd && random.Next(5) > 0 ? "Click lane"
                    : action == "Click ground" && random.Next(2) == 0 ? "Click road" : action;
            }
        }

        // The table in the document of TDL. A row has several steps, handles or results that lead to the same step, or
        // stay at their own.
        private static IEnumerable<(string, string, string, string, string)> ReadWays()
        {
            const string path = "docs/02. UniEngine/03-Services/UniTraffic/02. TDL.md";
            var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (!File.Exists(Path.Combine(folder.FullName, path))) folder = folder.Parent;
            var gestures = new Dictionary<string, string>
            {
                ["누르기"] = "Click", ["지우기"] = "Delete", ["당겨지우기"] = "Close", ["잡기"] = "Press", ["놓기"] = "Release",
            };

            return File.ReadAllLines(Path.Combine(folder.FullName, path))
                .SkipWhile(line => line != "| 지금 | 손잡이 | 손동작 | 결과 | 다음 |").Skip(2)
                .TakeWhile(line => line != "")
                .Select(line => line.Trim('|').Split('|').Select(cell => cell.Replace(" ", "")).ToArray())
                .SelectMany(cells => cells[0].Split(',').SelectMany(step => cells[1].Split(',').SelectMany(handle =>
                    cells[3].Split(',').Select(result => (
                        step, Read(handle), gestures[cells[2]], Read(result), cells[4])))));

            static string Read(string cell) => cell == "-" ? "None" : cell;
        }


        // Another editor only gets the sentences. Whenever nothing is dragged, the roads of both are the same.
        private class Run
        {
            // Front
            public HashSet<(TdlStep, string)> Seen { get; } = new();
            // What a gesture at a step and at a handle has led to.
            public HashSet<(string, string, string, string, string)> Ways { get; } = new();

            public bool IsFull => _editor.Roads.Count >= MaxRoads;
            public bool IsNew(string action) => !Seen.Contains((_hand.Step, action));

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
            // Where something was taken, and what was pointed at last.
            private Vector2 _start;
            private Detection<Vector2> _detection;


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

            // Where a gesture is refused, and where nothing can be deleted. They are seldom met by chance.
            public void VisitRarePlaces()
            {
                _editor.Run("DEFINE road c FROM p3, (60, 14) WITH two");
                var (road, end) = (_editor.FindRoads("r2").Single(), (Node)_editor.Find("p1").Single());
                Point(PointAt(road), RoadHandle.OfShoulder(road, isRight: false));
                Press();
                _hand.Drag(_start + new Vector2(0f, 4f));
                Release();
                Point(new Detection<Vector2>(new Vector2(59.7f, 0f), segment: BrushHand.GetLine(road)));
                Click();
                Point(new Detection<Vector2>(end.Position, end));
                Press();
                foreach (var way in new[] { 5f, 0f }) _hand.Drag(_start + new Vector2(way, 0f));
                Release();
                _hand.IsDeleting = true;
                Point(new Detection<Vector2>(end.Position, end));
                Click();
                Follow();

                // The outer lane, which another road goes on from.
                _editor.Run("DEFINE point q ON r1 AT 0 SIDE -4.5 DEFINE road d FROM q, (-110, 40) WITH one");
                Follow();
                var lane = new LanePick(_editor.Roads[0], 20f, _editor.Roads[0].Lanes[0]);
                Point(new Detection<Vector2>(lane.Position), RoadHandle.OfLane(lane));
                Click();
                (_hand.IsDeleting, _hand.IsClosing) = (false, true);
                Click();
                _hand.IsClosing = false;
            }

            public void Do(string action, int step)
            {
                _random = new Random(_seed * 104729 + step * 7919 + action.Sum(letter => letter));
                Seen.Add((_hand.Step, action));
                Apply(action);

                CheckState(action);
                Follow();
                Assert.That(_editor.Sentences, Is.EqualTo(_other.Sentences), action);
                if (_isChecking && _hand.Step != TdlStep.Move)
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

            // What is begun is there as long as it is at that step.
            private void CheckState(string action)
            {
                var (step, hasStart, hasLanes) = (_hand.Step, _hand.Next.HasValue, _hand.Lanes != null);
                Assert.That(_hand.Handle != TdlHandle.None, Is.EqualTo(step == TdlStep.Select), action);
                // Select is there with nothing below it, also after something has failed.
                Assert.That(_hand.Root.Children.Any(job => job.IsActive), Is.EqualTo(step != TdlStep.Select), action);
                Assert.That(hasLanes, Is.EqualTo(step == TdlStep.SelectLanes), action);
                // Nothing can branch off where a road has just branched off itself.
                if (step != TdlStep.SelectLanes) Assert.That(hasStart, Is.EqualTo(step == TdlStep.DrawSpine), action);
                Assert.That(_hand.Mover.State != ManipulatorState.Idle, Is.EqualTo(step == TdlStep.Move), action);

                var canGetLane = _hand.Pointed?.Avenue.Lanes.Count < _hand.MostLanes;
                Assert.That(_hand.Change.HasValue, Is.EqualTo(step == TdlStep.ModifyShoulder
                    || step == TdlStep.Select && (_hand.IsDeleting ? _hand.Marked is Lane
                        : _hand.Handle == TdlHandle.NewLane && canGetLane)), action);
                Assert.That((_hand.IsDeleting, _hand.IsClosing, _hand.Marked),
                    Is.EqualTo((false, false, (object)null)));
            }

            // Actions --------------------
            private void Apply(string action)
            {
                var points = _editor.Names.Where(name => _editor.Find(name) is { Count: 1 } things && things[0] is Node)
                    .OrderBy(name => name).Select(name => (Node)_editor.Find(name)[0]).ToArray();
                var (point, road) = (Pick(points), Pick(_editor.Roads.ToArray()));
                // Often so few lanes that a road has all that it can get.
                (_hand.KeepsTemplate, _hand.MostLanes) = (_random.Next(3) == 0, _random.Next(3) == 0 ? 2 : 10);
                var gesture = action.Split(' ')[0];
                if (gesture is "Click" or "Delete" or "Close" or "Press")
                {
                    // Nothing is taken away while something else is begun, so that it is only another click. To close
                    // up means nothing but at a lane either.
                    (_hand.IsDeleting, _hand.IsClosing) = (gesture == "Delete", gesture == "Close");
                    if (!TryPoint(action[(gesture.Length + 1)..], point, road)) return;
                    if (gesture == "Press") Press();
                    else Click();
                    (_hand.IsDeleting, _hand.IsClosing) = (false, false);
                }
                else if (action == "Cancel")
                {
                    _hand.Cancel();
                    Assert.That(_hand.Step, Is.EqualTo(TdlStep.Select));
                }
                else if (action == "Drag") _hand.Drag(_start + PickWay(12) / (_hand.Step == TdlStep.Move ? 1f : 4f));
                else if (action == "Release") Release();
                else if (action == "Undo" && _editor.Sentences.Count > _count) _editor.Undo();
                else if (action == "Road" && _editor.Roads.Count < MaxRoads)
                    Try($"DEFINE road {Pick(new[] { "a", "b", "c" })} FROM {Write(PickWay(80))}, "
                        + $"{Write(PickWay(80))} WITH {Pick(new[] { "two", "four", "one" })}");
                else if (action == "Drop" && road != null)
                    Try($"DROP {_editor.GetName(BrushHand.GetLine(road))}");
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

            // Places --------------------
            // False where there is nothing to point at.
            private bool TryPoint(string place, Node point, Avenue road)
            {
                // Often the same road again, so that several of its lanes are selected.
                if (place == "lane" && _hand.Lanes != null && _random.Next(3) > 0) road = _hand.Lanes.Avenue;
                if (place == "point" && point == null || place != "point" && place != "ground" && road == null)
                {
                    (_hand.IsDeleting, _hand.IsClosing) = (false, false);
                    return false;
                }

                var isRight = _random.Next(2) == 0;
                if (place == "ground") Point(new Detection<Vector2>(PickWay(80)));
                else if (place == "point") Point(new Detection<Vector2>(point.Position, point));
                else if (place == "road") Point(new Detection<Vector2>(
                    road.Spine.GetPosition((road.Spine.Length * (float)_random.NextDouble(), 1f)),
                    segment: BrushHand.GetLine(road)));
                else if (place == "new lane") Point(PointAt(road), RoadHandle.OfNewLane(road, isRight));
                else if (place == "shoulder") Point(PointAt(road), RoadHandle.OfShoulder(road, isRight));
                else
                {
                    var along = _hand.Lanes?.Avenue == road ? _hand.Lanes.Along
                        : road.Spine.Length * _random.Next(5) / 4f;
                    var lane = new LanePick(road, along, Pick(road.Lanes.ToArray()));
                    Point(new Detection<Vector2>(lane.Position), RoadHandle.OfLane(lane));
                }

                return true;
            }

            private static Detection<Vector2> PointAt(Avenue road) =>
                new(road.Spine.GetPosition((road.Spine.Length / 2f, 0f)), segment: BrushHand.GetLine(road));

            private void Point(Detection<Vector2> detection, RoadHandle handle = null)
            {
                _detection = detection;
                _hand.Point(detection, handle);
            }

            // Gestures --------------------
            private void Remember(string gesture, TdlStep step, TdlHandle handle, object result) =>
                Ways.Add(($"{step}", $"{handle}", gesture, $"{result}", $"{_hand.Step}"));

            private void Click()
            {
                var (step, handle, canClick) = (_hand.Step, _hand.Handle, _hand.CanClick);
                var isClosing = _hand.IsClosing && handle == TdlHandle.Lanes;
                var isDeleting = isClosing || _hand.IsDeleting && step == TdlStep.Select;
                var (isSelecting, marked) = (!isDeleting && _hand.PointedLane != null, _hand.Marked);
                var isDrawing = step is TdlStep.DrawSpine or TdlStep.SelectLanes && !isSelecting;
                var isStart = !isDeleting && handle is TdlHandle.Ground or TdlHandle.Spine;
                if (IsFull && (isDrawing || !isDeleting && isStart)) return;

                var isOnRoad = _detection.Segment != null
                    || _detection.Node != null && _editor.Roads.Select(BrushHand.GetLine)
                        .Any(line => line.From == _detection.Node || line.To == _detection.Node);
                var click = _hand.Click();
                Remember(isClosing ? "Close" : isDeleting ? "Delete" : "Click", step, handle, click);

                // What would be done is known before the click.
                var expected = isDeleting && marked == null ? TdlClick.None
                    : isDeleting ? canClick ? TdlClick.Dropped : TdlClick.Refused
                    : isDrawing ? !canClick ? TdlClick.Refused : isOnRoad ? TdlClick.Joined : TdlClick.Drawn
                    : isSelecting ? TdlClick.Selected
                    : handle switch
                    {
                        TdlHandle.Ground or TdlHandle.Spine => canClick ? TdlClick.Started : TdlClick.Refused,
                        TdlHandle.NewLane => canClick ? TdlClick.Added : TdlClick.Refused,
                        _ => TdlClick.None,
                    };
                Assert.That(click, Is.EqualTo(expected), _hand.Refusal);
                if (click is TdlClick.Started or TdlClick.Drawn && !isOnRoad)
                    Assert.That(_hand.Next?.Start, Is.EqualTo(_detection.Position));
            }

            // Only a point, a road or a shoulder is held, and only when nothing else is begun.
            private void Press()
            {
                var (step, handle) = (_hand.Step, _hand.Handle);
                var isThere = handle is TdlHandle.Shoulder or TdlHandle.Spine
                    || handle == TdlHandle.Ground && _detection.Node != null;
                var isHeld = _hand.Press(_detection.Position);
                Assert.That(isHeld, Is.EqualTo(step == TdlStep.Select && isThere));
                if (isHeld) _start = _detection.Position;
                if (step == TdlStep.Select) Remember("Press", step, handle, isHeld ? "Held" : "None");
            }

            private void Release()
            {
                var (step, change, canChange) = (_hand.Step, _hand.Change, _hand.CanChange);
                var isShoulder = step == TdlStep.ModifyShoulder;
                var result = _hand.Release();
                Assert.That(result != ManipulatorResult.None, Is.EqualTo(isShoulder || step == TdlStep.Move));
                if (result == ManipulatorResult.None) return;

                Remember("Release", step, TdlHandle.None, result);
                if (isShoulder) Assert.That(result, Is.EqualTo(
                    change?.Template.Shoulder == change?.Road.Shoulder ? ManipulatorResult.Clicked
                    : canChange ? ManipulatorResult.Dragged : ManipulatorResult.Canceled), _hand.Refusal);
            }
        }
    }
}
