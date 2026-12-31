using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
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
            "Click new lane", "Click shoulder", "Click bend", "Delete ground", "Delete point", "Delete road",
            "Delete lane", "Delete new lane", "Delete shoulder", "Delete bend", "Close lane", "Close point",
            "Close road", "Press ground", "Press point", "Press road", "Press lane", "Press new lane",
            "Press shoulder", "Press bend", "Bend road", "Bend point", "Erase ground", "Erase point", "Erase road",
            "Erase lane", "Erase new lane", "Erase shoulder", "Erase bend", "Drag", "Drag", "Drag", "Release",
            "Release", "Drop selected", "Select", "Mode", "Undo", "Road", "Drop", "Drop",
        };


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomGestures(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => _actions.Distinct().ToArray(), history =>
                {
                    using var run = new Run(seed);
                    run.Verify(history);
                }), seed);

        // Long enough that every action comes at every state, and that every gesture ends in every way.
        [TestCase(0), TestCase(1), TestCase(2)]
        public void ManyGestures(int seed)
        {
            var random = new Random(seed);
            using var run = new Run(seed);
            run.VisitRarePlaces();
            for (int step = 0; step < 6000; step++) run.Do(Pick(), step);
            var states = new[]
            {
                TdlStep.SelectLanes, TdlStep.DrawSpine, TdlStep.ModifyShoulder, TdlStep.ModifySpine, TdlStep.Move,
                TdlStep.SelectRoads,
            }.Select(step => $"{step}").Concat(new[] { "CraftMode", "SelectionMode" });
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
                var other = _actions.FirstOrDefault(run.IsNew);
                if (other != null && random.Next(run.IsHolding ? 2 : 4) == 0) return other;
                // Everything begins at a mode, so that nothing is held for longer than it is needed.
                if (other == null && run.IsHolding && random.Next(2) == 0)
                    return random.Next(2) == 0 ? "Drag" : "Release";
                var isEnd = action is "Cancel" or "Undo" or "Drop" || action == "Mode" && run.IsCrafting;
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
                ["누르기"] = "Click", ["지우기"] = "Delete", ["당겨지우기"] = "Close", ["잡기"] = "Press",
                ["휘려고잡기"] = "Bend", ["지우려고잡기"] = "Erase", ["놓기"] = "Release",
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
        private class Run : IDisposable
        {
            // Front
            public HashSet<(string, string)> Seen { get; } = new();
            // What a gesture at a step and at a handle has led to.
            public HashSet<(string, string, string, string, string)> Ways { get; } = new();

            public bool IsFull => _editor.Roads.Count >= MaxRoads;
            public bool IsHolding => _hand.Step is TdlStep.Move or TdlStep.SelectRoads or TdlStep.ModifyShoulder
                or TdlStep.ModifySpine;
            public bool IsCrafting => _hand.Mode == TdlMode.Craft;
            public bool IsNew(string action) => !Seen.Contains((State, action));

            // Internal --------------------
            private const int MaxRoads = 8;
            private const string Roads = "DEFINE road a FROM (-60, 0), (0, 0), (60, 0) WITH four "
                + "DEFINE road b FROM p2, (0, 60) WITH two, quadratic((8, 30))";
            private readonly TdlEditor _editor = CreateEditor(Roads);
            private readonly TdlEditor _other = CreateEditor(Roads);
            private readonly TdlManipulator _hand;
            // Where the roads are that a rectangle finds.
            private readonly CollisionAgency2DRapier _agency = new();
            private readonly CollisionSpace2D _space = new();
            private readonly RoadColliders _colliders;
            private readonly int _count;
            private readonly int _seed;
            private Random _random;
            // Off for the steps that a shorter history has checked already.
            private bool _isChecking = true;
            // Where something was taken, and what was pointed at last, with the road that it belongs to.
            private Vector2 _start;
            private Detection<Vector2> _detection;
            private Avenue _road;
            // The one that was taken last, and how it lay and how wide its shoulders were.
            private Avenue _held;
            private Vector2[] _spine;
            private float _shoulder;
            // What a drag of a bend or of a shoulder shows now, and what it would write in the end, as texts. Null
            // where everything is as before.
            private string _shown;
            private string _written;
            private string State => _hand.Step == TdlStep.Idle ? $"{_hand.Mode}Mode" : $"{_hand.Step}";


            // Content --------------------
            public Run(int seed)
            {
                (_seed, _count, _random) = (seed, _editor.Sentences.Count, new Random(seed));
                _space.Connect(_agency);
                _colliders = new RoadColliders(_editor, _space, 2U, 1U);
                _hand = new TdlManipulator(_editor, BrushHand.TwoWay, _colliders);
                _hand.Mover.DragDistance = 0.5f;
                // The other one also runs what is only shown.
                _editor.HistoryLimit = _other.HistoryLimit = 20000;
                _editor.Changed += () => _shown = null;
                _editor.Changed += () => _space.Update(1f);
                _space.Update(1f);
            }

            public void Dispose()
            {
                _hand.Dispose();
                _colliders.Dispose();
                _space.Dispose();
                _agency.Dispose();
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
                // A curve that its lanes cannot follow, one that is let go of where it was, and one that fits.
                foreach (var way in new[] { new Vector2(0f, 200f), Vector2.Zero, new Vector2(0f, -4f) })
                {
                    Point(PointAt(road));
                    _hand.IsBending = true;
                    Press();
                    foreach (var part in new[] { 0.5f, 1f }) _hand.Drag(_start + way * part);
                    Release();
                    _hand.IsBending = false;
                }
                // Shoulders that fit.
                var first = _editor.Roads[0];
                Point(PointAt(first), RoadHandle.OfShoulder(first, isRight: false));
                Press();
                _hand.Drag(_start + new Vector2(0f, 0.5f));
                Release();
                Follow();
                _editor.Undo();
                Follow();
                // A road that has all the lanes that it can get.
                _hand.MostLanes = 2;
                Point(PointAt(road), RoadHandle.OfNewLane(road, isRight: true));
                Click();
                _hand.MostLanes = 10;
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

                // Roads of which one cannot go.
                end.IsLocked = true;
                foreach (var mode in new[] { TdlMode.Craft, TdlMode.Selection })
                {
                    (_hand.Mode, _hand.IsDeleting) = (mode, true);
                    Point(new Detection<Vector2>(new Vector2(-40f, 1f), segment: BrushHand.GetLine(_editor.Roads[0])));
                    Click();
                }
                Point(new Detection<Vector2>(new Vector2(-80f, -40f)));
                Press();
                foreach (var way in new[] { 5f, 100f }) _hand.Drag(_start + new Vector2(way, way));
                Release();
                end.IsLocked = false;
                // A Junction, without its roads.
                _hand.IsDeleting = true;
                var crossing = (Node)_editor.Find("p2").Single();
                Point(new Detection<Vector2>(crossing.Position, crossing));
                Click();
                Follow();
                _editor.Undo();
                Follow();
                _hand.IsDeleting = false;
                _hand.Mode = TdlMode.Craft;
            }

            public void Do(string action, int step)
            {
                _random = new Random(_seed * 104729 + step * 7919 + action.Sum(letter => letter));
                Seen.Add((State, action));
                Apply(action);

                CheckState(action);
                Follow();
                Assert.That(_editor.Sentences, Is.EqualTo(_other.Sentences), action);
                if (!_isChecking || _hand.Step == TdlStep.Move) return;
                if (_hand.Step is not (TdlStep.ModifyShoulder or TdlStep.ModifySpine) || _shown == null)
                {
                    Assert.That(Describe(_editor), Is.EqualTo(Describe(_other)), action);
                    return;
                }

                // It looks like after its text already.
                _other.Run(_shown);
                Assert.That(Describe(_editor), Is.EqualTo(Describe(_other)), _shown);
                _other.Undo();
            }

            // The text of what is dragged.
            private string WriteDragged()
            {
                var name = _editor.GetName(BrushHand.GetLine(_held));
                return _hand.Bending is { } bending
                    ? $"APPLY quadratic({_editor.Space.Write(bending.Bend)}) TO {name}"
                    : $"DEFINE template zz AS {_hand.Change?.Template} APPLY zz TO {name}";
            }

            private bool IsAsBefore() => _hand.Bending is { } bending ? bending.Spine.SequenceEqual(_spine)
                : _hand.Change is not { } change || change.Template.Shoulder == _shoulder;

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
                Assert.That(_hand.Handle != TdlHandle.None, Is.EqualTo(step == TdlStep.Idle), action);
                // The mode is always there, and nothing below it while nothing is begun, also after a failure.
                var mode = _hand.Root.Children.Single(each => each.IsActive);
                Assert.That(mode.Id, Is.EqualTo($"{_hand.Mode} Mode"), action);
                Assert.That(mode.Children.Any(job => job.IsActive), Is.EqualTo(step != TdlStep.Idle), action);
                if (step != TdlStep.Idle && step != TdlStep.Move)
                    Assert.That(IsCrafting, Is.EqualTo(step != TdlStep.SelectRoads), action);
                // They stay until the road is drawn, also when it has got its bend before.
                if (step == TdlStep.SelectLanes) Assert.That(hasLanes, Is.True, action);
                else if (hasLanes) Assert.That(step, Is.EqualTo(TdlStep.DrawSpine), action);
                // Nothing can branch off where a road has just branched off itself.
                if (step != TdlStep.SelectLanes) Assert.That(hasStart, Is.EqualTo(step == TdlStep.DrawSpine), action);
                Assert.That(_hand.Mover.State != ManipulatorState.Idle, Is.EqualTo(step == TdlStep.Move), action);
                Assert.That(!_hand.Area.HasValue || step == TdlStep.SelectRoads, Is.True, action);
                // Every selected collider belongs to a road that is there.
                Assert.That(_hand.Selection.Selections.Select(handle => handle.Subject).Distinct(),
                    Is.EquivalentTo(_hand.Selected), action);
                if (IsCrafting) Assert.That(_hand.Selected, Is.Empty, action);
                Assert.That(_hand.SelectedJunctions, IsCrafting ? Is.Empty : Is.SubsetOf(_editor.Junctions), action);

                var canGetLane = _hand.Pointed?.Avenue.Lanes.Count < _hand.MostLanes;
                Assert.That(!_hand.Bending.HasValue || step == TdlStep.ModifySpine, Is.True, action);
                Assert.That(!_hand.AwaitsBend && !_hand.Bend.HasValue
                    || step is TdlStep.DrawSpine or TdlStep.SelectLanes, Is.True, action);
                Assert.That(_hand.AwaitsBend, Is.EqualTo(
                    hasStart && _hand.SpineType == SpineType.Quadratic && _hand.Bend == null), action);
                Assert.That(_hand.Change.HasValue, Is.EqualTo(step == TdlStep.ModifyShoulder
                    || _hand.Handle == TdlHandle.NewLane && canGetLane), action);
                Assert.That((_hand.IsDeleting, _hand.IsClosing, _hand.IsBending, _hand.Marked),
                    Is.EqualTo((false, false, false, (object)null)));
            }

            // Actions --------------------
            private void Apply(string action)
            {
                var points = _editor.Names.Where(name => _editor.Find(name) is { Count: 1 } things && things[0] is Node)
                    .OrderBy(name => name).Select(name => (Node)_editor.Find(name)[0]).ToArray();
                var (point, road) = (Pick(points), Pick(_editor.Roads.ToArray()));
                // Often so few lanes that a road has all that it can get.
                (_hand.KeepsTemplate, _hand.MostLanes) = (_random.Next(3) == 0, _random.Next(3) == 0 ? 2 : 10);
                if (_random.Next(8) == 0)
                    _hand.SpineType = _random.Next(3) == 0 ? SpineType.Quadratic : SpineType.Straight;
                var gesture = action.Split(' ')[0];
                (_hand.Selector.IsEnclosing, _hand.SelectType) = (_random.Next(3) == 0, (SelectType)_random.Next(3));
                if (gesture is "Click" or "Delete" or "Close" or "Press" or "Bend" or "Erase")
                {
                    // Nothing is taken away while something else is begun, so that it is only another click. To close
                    // up means nothing but at a lane either.
                    (_hand.IsDeleting, _hand.IsClosing, _hand.IsBending) = (
                        gesture is "Delete" or "Erase", gesture == "Close", gesture == "Bend");
                    if (!TryPoint(action[(gesture.Length + 1)..], point, road)) return;
                    if (gesture is "Press" or "Bend" or "Erase") Press();
                    else Click();
                    (_hand.IsDeleting, _hand.IsClosing, _hand.IsBending) = (false, false, false);
                }
                else if (action == "Cancel")
                {
                    _hand.Cancel();
                    Assert.That(_hand.Step, Is.EqualTo(TdlStep.Idle));
                }
                else if (action == "Drag") Drag();
                else if (action == "Drop selected") DropSelected();
                // Someone else can do so at any time, but it would only be in the way of what is checked here.
                else if (action == "Select" && !IsCrafting)
                    _hand.Selection.Select(road == null ? Array.Empty<ColliderHandle>() : _colliders.Find(road),
                        _random.Next(3) == 0 ? SelectType.Clean : SelectType.Additional);
                else if (action == "Mode")
                {
                    _hand.Mode = IsCrafting ? TdlMode.Selection : TdlMode.Craft;
                    Assert.That(_hand.Step, Is.EqualTo(TdlStep.Idle));
                }
                else if (action == "Release") Release();
                else if (action == "Undo" && _editor.Sentences.Count > _count) _editor.Undo();
                else if (action == "Road" && _editor.Roads.Count < MaxRoads)
                    Try($"DEFINE road {Pick(new[] { "a", "b", "c" })} FROM {Write(PickWay(80))}, "
                        + $"{Write(PickWay(80))} WITH {Pick(new[] { "two", "four", "one" })}"
                        + (_random.Next(2) == 0 ? "" : $", quadratic({Write(PickWay(60))})"));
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
                // What is only shown is put back before each text, also when nothing comes of it.
                catch (GdlException) { _shown = null; }
            }

            // Places --------------------
            // False where there is nothing to point at.
            private bool TryPoint(string place, Node point, Avenue road)
            {
                // Often the same road again, so that several of its lanes are selected.
                if (place == "lane" && _hand.Lanes != null && _random.Next(3) > 0) road = _hand.Lanes.Avenue;
                if (place == "bend") road = Pick(_editor.Roads.Where(HasBend).ToArray());
                if (place == "point" && point == null || place != "point" && place != "ground" && road == null)
                {
                    (_hand.IsDeleting, _hand.IsClosing, _hand.IsBending) = (false, false, false);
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
                else if (place == "bend") Point(new Detection<Vector2>(
                    BrushHand.GetLine(road).ShaperEntry.Handles[0].Position), RoadHandle.OfBend(road));
                else
                {
                    var along = _hand.Lanes?.Avenue == road ? _hand.Lanes.Along
                        : road.Spine.Length * _random.Next(5) / 4f;
                    // A Junction can have some of them there, and between those that are left.
                    var lanes = road.Lanes.Where(lane => road.GetWay(lane) is var way
                        && way.From.Along <= along && along <= way.To.Along).ToArray();
                    if (lanes.Length == 0) return TryPoint("ground", point, road);
                    var lane = new LanePick(road, along, Pick(lanes));
                    Point(new Detection<Vector2>(lane.Position), RoadHandle.OfLane(lane));
                }

                return true;
            }

            private static bool HasBend(Avenue road) => BrushHand.GetLine(road).ShaperEntry != null;

            private static Detection<Vector2> PointAt(Avenue road) =>
                new(road.Spine.GetPosition((road.Spine.Length / 2f, 0f)), segment: BrushHand.GetLine(road));

            private void Point(Detection<Vector2> detection, RoadHandle handle = null)
            {
                _detection = detection;
                _road = handle?.Avenue ?? (detection.Node != null ? null
                    : _editor.Roads.FirstOrDefault(road => BrushHand.GetLine(road) == detection.Segment));
                _hand.Point(detection, handle);
            }

            // Gestures --------------------
            private void Remember(string gesture, string state, TdlHandle handle, object result) =>
                Ways.Add((state, $"{handle}", gesture, $"{result}", State));

            private static bool IsLocked(Avenue road) => new[]
            {
                BrushHand.GetLine(road).From, BrushHand.GetLine(road).To,
            }.Any(point => point is Node { IsLocked: true });

            private void Click()
            {
                var (step, state, handle, canClick) = (_hand.Step, State, _hand.Handle, _hand.CanClick);
                var isClosing = _hand.IsClosing && handle == TdlHandle.Lanes;
                var isDeleting = isClosing || _hand.IsDeleting && step == TdlStep.Idle;
                var (isSelecting, marked) = (!isDeleting && _hand.PointedLane != null, _hand.Marked);
                var isBending = _hand.AwaitsBend;
                var isDrawing = step is TdlStep.DrawSpine or TdlStep.SelectLanes && !isSelecting;
                var isStart = IsCrafting && !isDeleting && handle is TdlHandle.Ground or TdlHandle.Spine;
                if (IsFull && (isDrawing || IsCrafting && !isDeleting && isStart)) return;
                var (together, selected) = (_hand.MarkedRoads, _hand.Selected);
                var (corners, junctions) = (_hand.MarkedJunctions, _hand.SelectedJunctions);
                // What a click means where only whole things are meant.
                var corner = IsCrafting || step != TdlStep.Idle || _detection.Node == null ? null
                    : _editor.Junctions.FirstOrDefault(each => _editor.FindPoints(each).Contains(_detection.Node));
                if (!IsCrafting && step == TdlStep.Idle)
                {
                    Assert.That(handle, Is.EqualTo(_road == null ? TdlHandle.Ground : TdlHandle.Spine));
                    Assert.That((_hand.PointedRoad, _hand.PointedJunction, marked), Is.EqualTo(
                        (_road, corner, isDeleting ? (object)_road ?? corner : null)));
                }
                var isTogether = marked is Avenue && selected.Contains(marked)
                    || marked is Junction && junctions.Contains(marked);
                Assert.That(corners, Is.EqualTo(isTogether ? junctions
                    : marked is Junction single ? new[] { single } : Array.Empty<Junction>()));
                if (isTogether) Assert.That(together, Is.EqualTo(selected));
                else if (marked is Avenue one) Assert.That(together, Is.EqualTo(new[] { one }));
                else Assert.That(together, Is.EqualTo(
                    _hand.IsDeleting && _hand.Area is { Roads: var caught } ? caught : Array.Empty<Avenue>()));

                var isOnRoad = _detection.Segment != null
                    || _detection.Node != null && _editor.Roads.Select(BrushHand.GetLine)
                        .Any(line => line.From == _detection.Node || line.To == _detection.Node);
                var click = _hand.Click();
                Remember(isClosing ? "Close" : isDeleting ? "Delete" : "Click", state, handle, click);

                // What would be done is known before the click.
                var picked = _road == null ? Array.Empty<Avenue>() : new[] { _road };
                var next = isDeleting ? click == TdlClick.Dropped ? selected.Except(together) : selected
                    : IsCrafting || step != TdlStep.Idle ? selected : _hand.SelectType switch
                    {
                        SelectType.Clean => picked,
                        SelectType.Additional => selected.Union(picked),
                        _ => selected.Except(picked),
                    };
                Assert.That(_hand.Selected, Is.EquivalentTo(next));
                if (!IsCrafting && !isDeleting && step == TdlStep.Idle)
                {
                    var met = corner == null ? Array.Empty<Junction>() : new[] { corner };
                    Assert.That(_hand.SelectedJunctions, Is.EquivalentTo(_hand.SelectType switch
                    {
                        SelectType.Clean => met,
                        SelectType.Additional => junctions.Union(met),
                        _ => junctions.Except(met),
                    }));
                }
                var expected = isDeleting && marked == null ? TdlClick.None
                    : isDeleting && together.Any(IsLocked) ? TdlClick.Refused
                    : !isDeleting && !IsCrafting ? step == TdlStep.Idle && canClick ? TdlClick.Selected : TdlClick.None
                    : isDeleting ? canClick ? TdlClick.Dropped : TdlClick.Refused
                    : isDrawing ? !canClick ? TdlClick.Refused : isBending ? TdlClick.Bent
                        : isOnRoad ? TdlClick.Joined : TdlClick.Drawn
                    : isSelecting ? TdlClick.Selected
                    : handle switch
                    {
                        TdlHandle.Ground or TdlHandle.Spine => canClick ? TdlClick.Started : TdlClick.Refused,
                        TdlHandle.NewLane => canClick ? TdlClick.Added : TdlClick.Refused,
                        _ => TdlClick.None,
                    };
                Assert.That(click, Is.EqualTo(expected), _hand.Refusal);
                if (marked is Avenue && click == TdlClick.Dropped)
                    Assert.That(_editor.Roads.Intersect(together), Is.Empty);
                if (click == TdlClick.Dropped) Assert.That(_editor.Junctions.Intersect(corners), Is.Empty);
                if (click is TdlClick.Selected or TdlClick.None && !IsCrafting && step == TdlStep.Idle)
                    Assert.That(click == TdlClick.Selected, Is.EqualTo(
                        !_hand.Selected.SequenceEqual(selected) || !_hand.SelectedJunctions.SequenceEqual(junctions)));
                if (click is TdlClick.Started or TdlClick.Drawn && !isOnRoad)
                    Assert.That(_hand.Next?.Start, Is.EqualTo(_detection.Position));
            }

            // A point, a road, a shoulder or a bend is held to change it. To select, a road is held, and a rectangle
            // begins anywhere else and to delete. Nothing is while something else is begun.
            private void Press()
            {
                var (step, state, handle, selected) = (_hand.Step, State, _hand.Handle, _hand.Selected);
                var isThere = !_hand.IsDeleting && (handle is TdlHandle.Shoulder or TdlHandle.Spine or TdlHandle.Bend
                    || IsCrafting && handle == TdlHandle.Ground && _detection.Node != null);
                var isHeld = _hand.Press(_detection.Position);
                Assert.That(isHeld, Is.EqualTo(step == TdlStep.Idle && (isThere || !IsCrafting)));
                if (isHeld)
                {
                    (_start, _held, _shown, _written) = (_detection.Position, _road, null, null);
                    _spine = _road == null ? null
                        : BrushHand.GetLine(_road).Hinges.Select(hinge => hinge.Position).ToArray();
                    _shoulder = _road?.Shoulder ?? 0f;
                }
                if (step != TdlStep.Idle) return;
                var isBent = IsCrafting && _hand.IsBending && _detection.Segment != null;
                Remember(_hand.IsDeleting ? "Erase" : isBent ? "Bend" : "Press", state, handle,
                    isHeld ? "Held" : "None");
                Assert.That(_hand.Step == TdlStep.ModifySpine,
                    Is.EqualTo(isBent || handle == TdlHandle.Bend && isThere));
                Assert.That(_hand.Step == TdlStep.SelectRoads, Is.EqualTo(!IsCrafting && !isThere));
                Assert.That(_hand.Selected, Is.EqualTo(selected));
            }

            // Several roads often do not fit where a single one does, so they mostly go only a little.
            private void Drag()
            {
                var way = _hand.Step switch
                {
                    TdlStep.SelectRoads => PickWay(120),
                    TdlStep.Move => PickWay(12),
                    _ => PickWay(12) / 4f,
                };
                var selected = _hand.Selected;
                _hand.Drag(_start + way);
                if (_hand.Step is TdlStep.ModifyShoulder or TdlStep.ModifySpine
                    && (_hand.Bending ?? (object)_hand.Change) != null && _hand.CanChange)
                    (_shown, _written) = (WriteDragged(), IsAsBefore() ? null : WriteDragged());
                // What is dragged is selected from then on.
                if (_hand.Step == TdlStep.Move && !IsCrafting && _hand.Mover.State == ManipulatorState.Dragging)
                    Assert.That(_hand.Selected, Is.EqualTo(selected.Contains(_held) ? selected : new[] { _held }));
                if (_hand.Step != TdlStep.SelectRoads || way.Length() <= _hand.Mover.DragDistance) return;

                var (corner, selector) = (_start + way, _hand.Selector);
                var (low, high) = (Vector2.Min(_start, corner), Vector2.Max(_start, corner));
                Assert.That(_hand.Area.Value.Corners, Is.EqualTo(new[]
                {
                    _start, new Vector2(corner.X, _start.Y), corner, new Vector2(_start.X, corner.Y),
                }).Using<Vector2>((one, other) => Vector2.Distance(one, other) < 0.001f));
                foreach (var road in _editor.Roads)
                {
                    var gap = FindGap(road, low, high, selector.IsEnclosing);
                    // Too near to tell.
                    if (MathF.Abs(gap) > 0.2f) Assert.That(_hand.Area.Value.Roads.Contains(road),
                        Is.EqualTo(gap < 0f), $"{gap} for {low} to {high}, {selector.IsEnclosing}");
                }
            }

            // How far the pavement lies outside of a rectangle, or the farthest place of it. Negative inside.
            private static float FindGap(Avenue road, Vector2 low, Vector2 high, bool isEnclosing)
            {
                var shape = ((RoadLine)BrushHand.GetLine(road)).Shape;
                var sides = road.Lanes.SelectMany(lane => new[] { -1f, 1f }.Select(sign =>
                    road.Spine.GetPlace(lane.Start).Side + sign * (lane.Width / 2f + road.Shoulder))).ToArray();
                var (steps, widths) = ((int)(shape.Length / 0.1f) + 1, (int)((sides.Max() - sides.Min()) / 0.1f) + 1);
                var gaps = Enumerable.Range(0, steps + 1).SelectMany(i =>
                {
                    var along = shape.Length * i / steps;
                    var (place, way) = (shape.GetPosition(along), shape.GetDirection(along));
                    var count = isEnclosing ? 1 : widths;
                    return Enumerable.Range(0, count + 1).Select(j => place + new Vector2(way.Y, -way.X)
                        * (sides.Min() + (sides.Max() - sides.Min()) * j / count));
                }).Select(place => MathF.Max(
                    MathF.Max(low.X - place.X, place.X - high.X), MathF.Max(low.Y - place.Y, place.Y - high.Y)));

                return isEnclosing ? gaps.Max() : gaps.Min();
            }

            private void DropSelected()
            {
                var (step, selected, roads) = (_hand.Step, _hand.Selected, _editor.Roads);
                var junctions = _hand.SelectedJunctions;
                var isMeant = step == TdlStep.Idle && selected.Count + junctions.Count > 0;
                var expected = isMeant ? TdlClick.Dropped : TdlClick.None;
                Assert.That(_hand.DropSelected(), Is.EqualTo(expected), _hand.Refusal);
                Assert.That(_editor.Roads, Is.EqualTo(isMeant ? roads.Except(selected) : roads));
                if (isMeant) Assert.That(_editor.Junctions.Intersect(junctions), Is.Empty);
                else Assert.That((_hand.Step, _hand.Selected.Count), Is.EqualTo((step, selected.Count)));
            }

            private void Release()
            {
                var (step, state, change, canChange) = (_hand.Step, State, _hand.Change, _hand.CanChange);
                var (isShoulder, isBend, bending) = (
                    step == TdlStep.ModifyShoulder, step == TdlStep.ModifySpine, _hand.Bending);
                var isSame = IsAsBefore();
                if (step == TdlStep.SelectRoads && _random.Next(3) == 0) _hand.IsDeleting = true;
                var type = _hand.SelectType = (SelectType)_random.Next(3);
                var (area, before, roads) = (_hand.Area, _hand.Selected, _editor.Roads);
                // It is asked for again in the end.
                var isEnclosing = _hand.Selector.IsEnclosing;
                if (area != null)
                {
                    _hand.Drag(_hand.Selector.End);
                    area = _hand.Area;
                }
                var result = _hand.Release();
                Assert.That(result != ManipulatorResult.None,
                    Is.EqualTo(isShoulder || isBend || step is TdlStep.Move or TdlStep.SelectRoads));
                if (area is { Roads: var caught } && _hand.IsDeleting)
                    Assert.That(_editor.Roads, Is.EqualTo(
                        result == ManipulatorResult.Dragged ? roads.Except(caught) : roads));
                else if (area is { Roads: var found }) Assert.That(_hand.Selected, Is.EquivalentTo(type switch
                {
                    SelectType.Clean => found,
                    SelectType.Additional => before.Union(found),
                    _ => before.Except(found),
                }), $"{type}, {isEnclosing}");
                else Assert.That(_hand.Selected, Is.EqualTo(before));
                _hand.IsDeleting = false;
                // What does not fit stops where it did.
                if (isBend || isShoulder) Assert.That(result, Is.EqualTo(isSame ? ManipulatorResult.Clicked
                    : canChange || _written != null ? ManipulatorResult.Dragged : ManipulatorResult.Canceled),
                    _hand.Refusal);
                if (result == ManipulatorResult.None) return;

                Remember("Release", state, TdlHandle.None, result);
            }
        }
    }
}
