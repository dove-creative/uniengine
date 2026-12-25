using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Gdl")]
    [Category("NetworkManipulators")]
    public class GdlManipulatorStateTests
    {
        private static readonly string[] _actions =
        {
            "PressPoint", "PressPoint", "PressLine", "PressHandle", "PressNothing", "Near", "Far", "Far", "Back",
            "Release", "Release", "Release", "Cancel", "Adding", "Drop", "DropHeld", "Text", "Undo",
        };


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomGestures(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => _actions.Distinct().ToArray(), history => new Run(seed).Verify(history)), seed);

        // Long enough that every action comes at every state.
        [TestCase(0), TestCase(1), TestCase(2)]
        public void ManyGestures(int seed)
        {
            var random = new Random(seed);
            var run = new Run(seed);
            for (int step = 0; step < 2000; step++) run.Do(_actions[random.Next(_actions.Length)], step);
            Assert.That(run.Seen, Has.Count.EqualTo(3 * _actions.Distinct().Count()));
            Assert.That(run.Results, Is.EquivalentTo(Enum.GetValues(typeof(ManipulatorResult))));
        }


        // Works out by itself what a gesture should do, with whole numbers so that all places are exact.
        private class Run
        {
            // Front
            public HashSet<(ManipulatorState, string)> Seen { get; } = new();
            public HashSet<ManipulatorResult> Results { get; } = new();

            // Internal --------------------
            private readonly GdlEditor<Vector2> _editor = CreateEditor(
                "DEFINE point a AS (0, 0) DEFINE point b AS (20, 0) DEFINE point c AS (0, 20) DEFINE point d AS (9, 9)"
                + " DEFINE line ab FROM a, b DEFINE line ac FROM a, c DEFINE line bc FROM b, c WITH quadratic((30, 30))"
                + " DEFINE point g ON ab AT 5");
            private readonly GdlManipulator<Vector2> _hand;
            private readonly int _seed;
            private readonly int _firstCount;
            private Random _random;

            // What the hand should be like.
            private ManipulatorState _state;
            private string _held;
            private bool _isHandle;
            private bool _isAdding;
            private Vector2 _origin;
            private Vector2 _way;
            private List<string> _selected = new();
            private string[] _dragged = Array.Empty<string>();


            // Content --------------------
            public Run(int seed)
            {
                _seed = seed;
                _hand = new GdlManipulator<Vector2>(_editor) { DragDistance = 2f };
                _firstCount = _editor.Sentences.Count;
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++) Do(history[step], step);
            }

            public void Do(string action, int step)
            {
                _random = new Random(_seed * 104729 + step * 7919 + action.Sum(letter => letter));
                Seen.Add((_state, action));
                Apply(action);
                Check();
            }

            private void Check()
            {
                Assert.That(_hand.State, Is.EqualTo(_state));
                Assert.That(_hand.Selected.Select(_editor.GetName), Is.EqualTo(_selected));
                Assert.That(_hand.Held == null, Is.EqualTo(_held == null));
                Assert.That(_hand.Dragged.Count, Is.EqualTo(_dragged.Length));
                CheckConnections(_editor);
            }

            // Actions --------------------
            private void Apply(string action)
            {
                if (action.StartsWith("Press")) Press(action.Substring("Press".Length));
                else if (action == "Near") Move(new Vector2(_random.Next(-1, 2), 1));
                else if (action == "Far") Move(new Vector2(_random.Next(3, 9), _random.Next(-9, 9)));
                else if (action == "Back") Move(Vector2.Zero);
                else if (action == "Release") Release();
                else if (action == "Cancel")
                {
                    Assert.That(_hand.Cancel(), Is.EqualTo(_state != ManipulatorState.Idle));
                    LetGo();
                }
                else if (action == "Adding") _hand.IsAdding = _isAdding = !_isAdding;
                else if (action == "Drop")
                {
                    var things = _selected.ToArray();
                    Assert.That(_hand.DropSelected(), Is.EqualTo(things.Length > 0));
                    if (things.Length > 0) AfterDrop();
                    KeepNetwork();
                }
                else if (action == "DropHeld")
                {
                    if (_held == null) return;
                    if (_editor.Find(_held).Count > 0) _editor.Run($"DROP {_held}");
                    AfterDrop();
                    KeepNetwork();
                }
                else if (action == "Text") _editor.Run($"MOVE {Pick("a", "b", "c", "d")} BY (1, 0)");
                else if (action == "Undo")
                {
                    // The network itself stays.
                    if (_editor.Sentences.Count > _firstCount) Assert.That(_editor.Undo(), Is.True);
                    KeepNetwork();
                }
            }

            // There is always a point left for the next action, because the last text that drops can be undone.
            private void KeepNetwork()
            {
                if (Pick("a", "b", "c", "d") == null) Assert.That(_editor.Undo(), Is.True);
                Assert.That(Pick("a", "b", "c", "d"), Is.Not.Null);
            }

            private void Press(string kind)
            {
                var name = kind == "Point" ? Pick("a", "b", "c", "d", "g")
                    : kind == "Line" ? Pick("ab", "ac", "bc")
                    : kind == "Handle" ? Pick("bc")
                    : null;
                var thing = name == null ? null : _editor.Find(name).Single();
                var line = thing as IReadOnlySegment<Vector2>;
                var handle = kind == "Handle" && line != null ? _editor.GetLine(name).ShaperEntry.Handles[0] : null;
                var place = thing is INode<Vector2> node ? node.Position : handle?.Position ?? new Vector2(3, 3);
                var detection = new Detection<Vector2>(place, thing as INode<Vector2>, line, handle);
                var isPressed = _hand.Press(place, detection);
                Assert.That(isPressed, Is.EqualTo(_state == ManipulatorState.Idle));
                if (!isPressed) return;

                (_state, _held, _isHandle, _way) = (ManipulatorState.Holding, name, handle != null, Vector2.Zero);
            }

            private void Move(Vector2 way)
            {
                _hand.Move(_hand.Start + way);
                if (_state == ManipulatorState.Idle) return;
                if (IsLost())
                {
                    LetGo();
                    return;
                }

                _way = way;
                if (_state == ManipulatorState.Dragging || way.Length() <= 2f) return;
                _state = ManipulatorState.Dragging;
                _origin = _isHandle ? GetPlaces()["handle"]
                    : _held != null && GetPlaces().TryGetValue(_held, out var place) ? place
                    : default;
                _dragged = _held == null ? Array.Empty<string>()
                    : _isHandle || !_isAdding && !_selected.Contains(_held) ? new[] { _held }
                    : _selected.Append(_held).Distinct().ToArray();
            }

            private void Release()
            {
                var places = GetPlaces();
                var count = _editor.Sentences.Count;
                var (isLost, isClick) = (IsLost(), _state == ManipulatorState.Holding);
                var moving = _dragged.Where(name => _editor.Find(name).Count > 0).ToArray();
                // A single point or handle goes to a place, whatever has happened to it since the drag began.
                var isSingle = _dragged.Length == 1 && (_isHandle || _dragged[0].Length == 1);
                // A point on a line only goes along when both ends of the line do.
                var isCarried = Moves("a") && Moves("b");
                var isDone = !isLost && !isClick && moving.Length > 0 && _way != Vector2.Zero
                    && (!moving.Contains("g") || isCarried);

                var result = _hand.Release();
                Results.Add(result);
                Assert.That(result, Is.EqualTo(_state == ManipulatorState.Idle ? ManipulatorResult.None
                    : isLost || !isClick && !isDone ? ManipulatorResult.Canceled
                    : isClick ? ManipulatorResult.Clicked
                    : ManipulatorResult.Dragged));

                Assert.That(_editor.Sentences.Count, Is.EqualTo(count + (isDone ? 1 : 0)));
                foreach (var (name, place) in places)
                {
                    var expected = !isDone || !Moves(name) ? place : (isSingle ? _origin : place) + _way;
                    Assert.That(GetPlaces()[name], Is.EqualTo(expected), name);
                }

                if (isDone && !_isHandle) _selected = moving.ToList();
                if (result == ManipulatorResult.Clicked && !_isHandle) Click();
                LetGo();

                // The ends and the handles go with their line.
                bool Moves(string name) => _isHandle ? name == "handle"
                    : moving.Contains(name) || moving.Any(each => each.Length == 2 && each.Contains(name))
                    || name == "handle" && moving.Contains("bc");
            }

            private void Click()
            {
                if (!_isAdding) _selected.Clear();
                if (_held != null && !_selected.Remove(_held)) _selected.Add(_held);
            }

            // Expectations --------------------
            private bool IsLost() => _held != null && _editor.Find(_held).Count == 0;
            private void AfterDrop() => _selected.RemoveAll(name => _editor.Find(name).Count == 0);

            private void LetGo() =>
                (_state, _held, _isHandle, _way, _dragged) =
                    (ManipulatorState.Idle, null, false, default, Array.Empty<string>());

            private Dictionary<string, Vector2> GetPlaces()
            {
                var places = new[] { "a", "b", "c", "d" }.Where(name => _editor.Find(name).Count > 0)
                    .ToDictionary(name => name, name => _editor.GetNode(name).Position);
                if (_editor.Find("bc").Count > 0)
                    places["handle"] = _editor.GetLine("bc").ShaperEntry.Handles[0].Position;

                return places;
            }

            private string Pick(params string[] names)
            {
                var there = names.Where(name => _editor.Find(name).Count > 0).ToArray();
                return there.Length == 0 ? null : there[_random.Next(there.Length)];
            }
        }
    }
}
