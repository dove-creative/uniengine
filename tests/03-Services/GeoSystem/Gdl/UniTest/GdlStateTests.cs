using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Gdl")]
    public class GdlStateTests
    {
        private static readonly string[] _actions =
        {
            "Point", "Attach", "Divide", "Line", "Curve", "Bend", "Name", "MoveTo", "MoveBy", "Split", "Drop",
            "SingleDrop", "Mistake", "Undo", "Replay",
        };


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomTexts(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => _actions, history => new Run(seed).Verify(history)), seed);

        // Every action once on a network that has something for it.
        [Test]
        public void EveryActionInOrder()
        {
            var before = new[] { "Point", "Line", "Attach", "Curve", "Point", "Line" };
            new Run(7).Verify(_actions.SelectMany(action => before.Append(action)).ToArray());
        }


        // What a sentence should do is worked out here without the editor: which places the points have, and what is
        // there. An undone text has to lead back to exactly the same objects.
        private class Run
        {
            // Internal
            private readonly GdlEditor<Vector2> _editor = CreateEditor();
            private readonly Stack<(Picture Picture, Dictionary<string, Vector2> Places)> _past = new();
            // Only ordinary points. The places of attached ones follow from their lines.
            private Dictionary<string, Vector2> _places = new();
            // Names of several things. What is left of them can be a single one, which has a name of its own.
            private readonly HashSet<string> _bundles = new() { "b" };
            private readonly int _seed;
            private Random _random;
            private int _nextName;


            // Content --------------------
            public Run(int seed) => _seed = seed;

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    // An action does the same each time that the history runs again.
                    _random = new Random(_seed * 104729 + step * 7919 + history[step].Sum(letter => letter));
                    Apply(history[step]);
                    if (step == history.Length - 1) Check();
                }
            }

            private void Check()
            {
                CheckConnections(_editor);
                foreach (var (name, place) in _places)
                    Assert.That(_editor.GetNode(name).Position, Is.EqualTo(place), name);
                Assert.That(FindAll<Node>(), Is.EquivalentTo(_places.Keys));
                foreach (var name in FindAll<ISegmentPin>())
                {
                    var pin = _editor.Get<ISegmentPin>(name);
                    var line = (IReadOnlySegment<Vector2>)pin.AnchorSegment;
                    var isThere = line.TryGetPosition(pin.Location, out var place);
                    Assert.That(((IPin)pin).IsValid, Is.EqualTo(isThere));
                    if (isThere) Assert.That(((INode<Vector2>)pin).Position, Is.EqualTo(place));
                }
            }

            // Actions --------------------
            private void Apply(string action)
            {
                var (nodes, pins, lines) = (FindAll<Node>(), FindAll<ISegmentPin>(), FindAll<Segment>());
                var points = nodes.Concat(pins).ToArray();
                var whole = lines.Where(name => _editor.GetLine(name).Length > 0.01f).ToArray();
                var name = $"n{_nextName++}";

                if (action == "Point") Do($"DEFINE point {name} AS {Next(out var place)}", () => _places[name] = place);
                else if (action == "Attach" && whole.Length > 0)
                {
                    var line = Pick(whole);
                    var distance = (float)_random.NextDouble() * _editor.GetLine(line).Length;
                    var end = _random.Next(2) == 0 ? "" : " FROM last";
                    Do($"DEFINE point {name} ON {line} AT {Write(distance)}{end}");
                }
                else if (action is "Line" or "Curve" && points.Length > 1)
                {
                    var from = Pick(points);
                    var curve = action == "Line" ? ""
                        : _random.Next(2) == 0 ? $" WITH quadratic({Next(out _)})"
                        : $" WITH cubic({Next(out _)}, {Next(out _)})";
                    Do($"DEFINE line {name} FROM {from}, {Pick(points.Where(each => each != from))}{curve}");
                }
                else if (action == "Divide" && whole.Length > 0)
                {
                    var (line, count) = (Pick(whole), _random.Next(2, 5));
                    if (count > 2) _bundles.Add(name);
                    Do($"DEFINE points {name} ON {line} INTO {count}");
                    Assert.That(_editor.Find(name).Count, Is.EqualTo(count - 1));
                }
                // Goes to a new place in the middle and from there to a point, which can be the first one again.
                else if (action == "Bend" && points.Length > 0)
                {
                    _bundles.Add(name);
                    var known = _editor.Names.ToHashSet();
                    Do($"DEFINE line {name} FROM {Pick(points)}, {Next(out var corner)}, {Pick(points)}",
                        () => _places[FindAll<Node>().Single(each => !known.Contains(each))] = corner);
                    Assert.That(_editor.FindWay(name).Count, Is.EqualTo(2));
                }
                else if (action == "Name" && points.Length > 0)
                    Do($"DEFINE b AS {Pick(points)}, {Pick(points.Concat(lines))}");
                else if (action == "MoveTo" && nodes.Length > 0)
                {
                    var node = Pick(nodes);
                    Do($"MOVE {node} TO {Next(out var target)}", () => _places[node] = target);
                }
                else if (action == "MoveBy" && nodes.Length > 0)
                {
                    var moving = nodes.Where(_ => _random.Next(3) == 0).DefaultIfEmpty(nodes[0]).ToArray();
                    Do($"MOVE {string.Join(", ", moving)} BY {Next(out var way)}", () =>
                    {
                        foreach (var node in moving) _places[node] += way;
                    });
                }
                else if (action == "Split" && pins.Length > 0) Split(Pick(pins), name);
                else if (action is "Drop" or "SingleDrop" && points.Length > 0)
                    Drop(Pick(points.Concat(lines)), action != "Drop");
                else if (action == "Mistake")
                {
                    var picture = new Picture(_editor);
                    var edits = nodes.Length == 0 ? "" : $"MOVE {Pick(nodes)} BY (1, 1) DROP {Pick(nodes)}";
                    Assert.Throws<GdlException>(() =>
                        _editor.Run($"DEFINE point x AS (0, 0) {edits} DEFINE line y FROM x, nobody"));
                    picture.CheckSame(new Picture(_editor));
                }
                else if (action == "Undo")
                {
                    Assert.That(_editor.Undo(), Is.EqualTo(_past.Count > 0));
                    if (_past.Count == 0) return;
                    var (picture, places) = _past.Pop();
                    picture.CheckSame(new Picture(_editor));
                    _places = places;
                }
                else if (action == "Replay")
                    Assert.That(CreateEditor(_editor.Sentences.ToArray()).Describe(), Is.EqualTo(_editor.Describe()));
            }

            private void Do(string text, Action expected = null)
            {
                _past.Push((new Picture(_editor), new Dictionary<string, Vector2>(_places)));
                _editor.Run(text);
                expected?.Invoke();
            }

            // A point in the middle becomes an ordinary one there, and the way along both parts is the way before.
            private void Split(string name, string back)
            {
                var pin = _editor.Get<ISegmentPin>(name);
                var line = (Segment)pin.AnchorSegment;
                var front = FindAll<Segment>().FirstOrDefault(each => _editor.GetLine(each) == line);
                if (front == null || !((IPin)pin).IsValid) return;

                var length = line.Length;
                var distance = pin.Location.ToDistance(length);
                if (distance < 0.01f || length - distance < 0.01f) return;
                var others = FindAttached(line).Where(each => each != name && ((IPin)_editor.Get<object>(each)).IsValid)
                    .ToDictionary(each => each, each => _editor.Get<INode<Vector2>>(each).Position);
                var place = ((INode<Vector2>)pin).Position;
                var isCurved = line.ShaperEntry != null;
                var ways = _bundles.Where(each => _editor.FindWay(each).Count > 0)
                    .ToDictionary(each => each, GetWayEnds);
                Do($"SPLIT {front} AT {name} INTO {front}, {back}",
                    () => _places[name] = _editor.GetNode(name).Position);

                // A curve bends away from its straight pieces by a part of their length.
                CheckNear(_places[name], place, isCurved ? 0.5f : 1e-3f);
                Assert.That(
                    line.Length + _editor.GetLine(back).Length,
                    Is.EqualTo(length).Within(isCurved ? 0.02f * length + 0.05f : 1e-2f));
                foreach (var (other, before) in others)
                    CheckNear(_editor.Get<INode<Vector2>>(other).Position, before, isCurved ? 0.5f : 1e-2f);
                // A way can end at the point itself, which is another object now.
                var node = _editor.GetNode(name);
                foreach (var (way, ends) in ways)
                    Assert.That(GetWayEnds(way), Is.EqualTo(ends.Select(end => end == pin ? node : end)));
            }

            private object[] GetWayEnds(string name)
            {
                var way = _editor.FindWay(name);
                return new object[]
                {
                    way[0].IsForward ? way[0].Source.From : way[0].Source.To,
                    way[^1].IsForward ? way[^1].Source.To : way[^1].Source.From,
                };
            }

            private void Drop(string name, bool isSingle)
            {
                var gone = new HashSet<object> { _editor.Find(name).Single() };
                var free = new List<string>();
                if (isSingle && gone.Single() is Segment line)
                {
                    // An ordinary point takes the place of each one that was attached.
                    free = FindAttached(line).ToList();
                    gone.UnionWith(free.SelectMany(_editor.Find));
                }

                for (var count = 0; !isSingle && count < gone.Count;)
                {
                    count = gone.Count;
                    gone.UnionWith(GetAll().Where(thing => thing is ISegmentPin pin
                        ? gone.Contains(pin.AnchorSegment)
                        : thing is Segment each && each.Nodes.Any(gone.Contains)));
                }

                var rest = GetAll().Where(thing => !gone.Contains(thing)).ToArray();
                var places = free.ToDictionary(each => each, each => _editor.Get<INode<Vector2>>(each).Position);
                Do($"{(isSingle ? "SINGLE " : "")}DROP {name}", () =>
                {
                    foreach (var node in _places.Keys.Where(node => _editor.Find(node).Count == 0).ToArray())
                        _places.Remove(node);
                    foreach (var (each, place) in places) _places[each] = place;
                });

                Assert.That(GetAll(), Is.EquivalentTo(rest.Concat(free.SelectMany(_editor.Find))));
            }

            // Picking --------------------
            private object[] GetAll() => _editor.Names.SelectMany(_editor.Find).Distinct().ToArray();
            private string[] FindAll<T>() => _editor.Names.Where(name =>
                !_bundles.Contains(name) && _editor.Find(name) is { Count: 1 } things && things[0] is T).ToArray();
            private IEnumerable<string> FindAttached(Segment line) =>
                FindAll<ISegmentPin>().Where(name => _editor.Get<ISegmentPin>(name).AnchorSegment == line);
            private string Pick(IEnumerable<string> names) => names.ElementAt(_random.Next(names.Count()));

            private string Next(out Vector2 position)
            {
                position = new Vector2(Coordinate(), Coordinate());
                return _editor.Space.Write(position);

                float Coordinate() => (float)_random.NextDouble() * 40f - 20f;
            }
        }
    }
}
