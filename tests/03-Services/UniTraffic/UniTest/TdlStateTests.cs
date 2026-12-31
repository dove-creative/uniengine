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
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class TdlStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomTexts(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[]
                {
                    "Road", "Road on", "Branch", "Branch off", "Split", "Click", "Move", "Drop", "Part", "Template",
                    "Apply", "Bend", "Drag", "Undo",
                },
                history => new Run(seed).Verify(history)), seed);

        // Every text is remembered with what the roads were before it. An Undo has to give that back, and a refused
        // text must not have changed anything.
        private class Run
        {
            // Internal --------------------
            private const int MaxRoads = 9;
            private static readonly string[] _templates =
            {
                "(-1.5b, 1.5f) WIDTH 3 SHOULDER 1", "(-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1",
                "(0f) WIDTH 3.5 SHOULDER 0.5", "(-5.125b, -1.5b, 2.25f) WIDTH 2.25, 3, 4.5",
            };
            private readonly int _seed;
            private readonly TdlEditor _editor = CreateEditor();
            private readonly Brush _brush;
            private readonly Stack<(string Roads, INode<Vector2> Anchor)> _before = new();
            private Detection<Vector2> _pointed;
            private Random _random = new(0);


            // Content --------------------
            public Run(int seed)
            {
                _seed = seed;
                _brush = new Brush(BrushHand.TwoWay, () => _pointed, _editor);
                _brush.Creator.Begin();
                _before.Push(("", null));
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(_seed * 104729 + step * 7919 + history[step].Sum(letter => letter));
                    Change(history[step]);
                }

                Assert.That(_editor.Junctions, Is.All.Matches<Junction>(junction => !junction.IsDisposed));
                CheckManySentences(_editor);
            }

            // Changes --------------------
            private void Change(string action)
            {
                var points = _editor.Names.Where(name => _editor.Find(name) is { Count: 1 } things && things[0] is Node)
                    .OrderBy(name => name).ToArray();
                var roads = _editor.Roads.Select(road => _editor.GetName(BrushHand.GetLine(road))).ToArray();
                var (point, road) = (Pick(points), Pick(roads));

                _brush.Lanes = null;
                if (action == "Undo") Undo();
                else if (action == "Click") Click(road);
                else if (action == "Drag" && point != null) Drag((Node)_editor.Find(point)[0]);
                else if (action == "Template")
                    Try($"DEFINE template {Pick(new[] { "two", "four", "one" })} AS {Pick(_templates)}");
                else if (action == "Apply" && road != null) Apply(road, Pick(roads));
                else if (action == "Bend" && road != null) Bend(road);
                else if (action.StartsWith("Road") && roads.Length < MaxRoads)
                {
                    var start = action == "Road on" ? point : null;
                    var from = start == null ? Vector2.Zero : ((Node)_editor.Find(start)[0]).Position;
                    var end = _random.Next(4) == 0 && point != start ? point : Write(PickPlace(from));
                    Try($"DEFINE road {Pick(new[] { "a", "b", "c" })} FROM {start ?? Write(PickPlace(from))}, {end} "
                        + $"WITH {Pick(new[] { "two", "four", "one" })}{WriteCurve(from)}");
                }
                else if (action.StartsWith("Branch") && road != null && roads.Length < MaxRoads)
                    Branch(_editor.FindRoads(road).Single(), action == "Branch off");
                else if (action == "Part" && _editor.Junctions.Count > 0)
                    Try("SINGLE DROP " + string.Join(", ",
                        _editor.FindPoints(Pick(_editor.Junctions.ToArray())).Select(_editor.GetName)));
                else if (action == "Split" && road != null)
                {
                    var length = BrushHand.GetLine(_editor.FindRoads(road).Single()).Length;
                    var place = MathF.Round(length * _random.NextSingle(), 1);
                    Try($"DEFINE point s ON {road} AT {FormattableString.Invariant($"{place}")} SPLIT {road} AT s"
                        + (_random.Next(2) == 0 ? ""
                            : $" DEFINE road d FROM s, {Write(PickPlace(Vector2.Zero))} WITH two"));
                }
                else if (action == "Move" && point != null)
                    Try(_random.Next(3) == 0 && road != null
                        ? $"MOVE {road} BY {Write(PickPlace(Vector2.Zero) / 5f)}"
                        : $"MOVE {point} BY {Write(PickPlace(Vector2.Zero) / 5f)}");
                else if (action == "Drop" && road != null)
                    Try($"{Pick(new[] { "DROP", "SINGLE DROP" })} {Pick(new[] { point, road })}");
            }

            private T Pick<T>(T[] things) => things.Length == 0 ? default : things[_random.Next(things.Length)];
            private Vector2 PickPlace(Vector2 from) => from + new Vector2(_random.Next(-60, 61), _random.Next(-60, 61));
            private static string Write(Vector2 place) => FormattableString.Invariant($"({place.X}, {place.Y})");
            // Every third road is a curve.
            private string WriteCurve(Vector2 from) =>
                _random.Next(3) > 0 ? "" : $", quadratic({Write(PickPlace(from))})";

            private void Try(string text)
            {
                var (before, anchor, names) = (Describe(_editor), _brush.Creator.AnchorNode, _editor.Names.ToArray());
                try
                {
                    _editor.Run(text);
                    _before.Push((before, anchor));
                }
                catch (GdlException)
                {
                    Assert.That(Describe(_editor), Is.EqualTo(before), text);
                    Assert.That(_editor.Names, Is.EquivalentTo(names), text);
                }
            }

            // Whether it can be done is known before, as a tool asks for it. For two roads at once nobody does.
            private void Apply(string road, string other)
            {
                var name = Pick(new[] { "two", "four", "one" });
                if (_random.Next(3) == 0)
                {
                    Try($"APPLY {name} TO {road}, {other}");
                    return;
                }

                var (count, network) = (_editor.Sentences.Count, _editor.Network);
                var canApply = network.CanApply(
                    network.FindRoad(_editor.FindRoads(road).Single()), _editor.FindTemplate(name));
                Try($"APPLY {name} TO {road}");
                Assert.That(_editor.Sentences.Count > count, Is.EqualTo(canApply), $"APPLY {name} TO {road}");
            }

            // By a new curve, or by a handle of the one that is there. Mostly not far from the middle.
            private void Bend(string road)
            {
                var line = BrushHand.GetLine(_editor.FindRoads(road).Single());
                var middle = (line.From.Position + line.To.Position) / 2f;
                var place = PickPlace(Vector2.Zero) / _random.Next(1, 5) + middle;
                var (count, network) = (_editor.Sentences.Count, _editor.Network);
                var canBend = network.CanBend(
                    network.Find(line), new RoadShape(line.From.Position, line.To.Position, place));
                var text = line.ShaperEntry != null && _random.Next(2) == 0
                    ? $"MOVE {road}.handles[0] TO {Write(place)}" : $"APPLY quadratic({Write(place)}) TO {road}";
                Try(text);
                Assert.That(_editor.Sentences.Count > count, Is.EqualTo(canBend), text);
            }

            // What the Brush says before is what the text can do.
            private void Click(string road)
            {
                if (_random.Next(4) == 0 && _brush.Creator.AnchorNode != null) _brush.Creator.Cancel();
                Click(road == null || _random.Next(2) == 0 ? null : _editor.FindRoads(road).Single(),
                    PickPlace(Vector2.Zero));
            }

            private void Click(Avenue road, Vector2 place)
            {
                var line = road == null ? null : BrushHand.GetLine(road);
                if (line != null) place = road.Spine.GetPosition((road.Spine.Length * _random.NextSingle(), 0f));
                _brush.Bend = _brush.Next is { Start: var start } && _random.Next(3) == 0
                    ? (start + place) / 2f + PickPlace(Vector2.Zero) / 3f : null;
                _pointed = new Detection<Vector2>(place, segment: line);
                _brush.Creator.Update();
                var (before, anchor, canDraw) = (Describe(_editor), _brush.Creator.AnchorNode, _brush.CanDraw);
                var count = _editor.Sentences.Count;
                var isFirst = anchor == null && _brush.Lanes == null;

                Assert.That(_brush.Creator.TryConfirm(out _), Is.EqualTo(canDraw || isFirst && line == null));
                if (canDraw) Assert.That(_brush.Bend, Is.Null);
                if (_editor.Sentences.Count > count) _before.Push((before, anchor));
                else Assert.That(Describe(_editor), Is.EqualTo(before));
            }

            // Off some lanes of a road, at one of its ends or somewhere on the way, by a text or by a click. Mostly it
            // is one that fits: the outer lanes, away to their side.
            private void Branch(Avenue road, bool isDrawn)
            {
                var length = road.Spine.Length;
                var along = _random.Next(4) switch { 0 => 0f, 1 => length, _ => length * _random.NextSingle() };
                if (along < 0.1f) along = 0f;
                if (length - along < 0.1f) along = length;
                // Those that a Junction has there cannot be picked.
                var lanes = road.Lanes.Where(lane => road.GetWay(lane) is var way
                    && way.From.Along <= along && along <= way.To.Along)
                    .OrderBy(lane => road.GetWay(lane).From.Side).ToArray();
                if (lanes.Length == 0) return;
                var (first, count, isRight) = (
                    _random.Next(lanes.Length), _random.Next(1, lanes.Length + 1), _random.Next(2) == 0);
                var isOuter = _random.Next(4) > 0;
                if (isOuter) first = isRight ? lanes.Length - count : 0;
                var picked = lanes.Skip(first).Take(count).ToArray();
                // Beside an Opening on both sides of them others are missing in between.
                LanePick pick;
                try { pick = new LanePick(road, along, picked); }
                catch (ArgumentException) { return; }
                var place = pick.Position + PickPlace(Vector2.Zero);
                if (isOuter)
                {
                    var angle = (_random.Next(2) == 0 ? 1f : -1f) * (1.6f - 1.3f * _random.NextSingle());
                    var way = road.Spine.GetDirection(0f) * MathF.Sin(angle)
                        + GetRight(road.Spine.GetDirection(0f)) * (isRight ? MathF.Cos(angle) : -MathF.Cos(angle));
                    place = pick.Position + way * _random.Next(30, 90);
                }

                if (isDrawn)
                {
                    _brush.Lanes = pick;
                    Click(_random.Next(3) == 0 ? Pick(_editor.Roads.ToArray()) : null, place);
                    return;
                }

                var isStart = _random.Next(2) == 0;
                var sides = pick.Lanes.Select(road.GetWay).ToArray();
                var (left, right) = (sides[0], sides[^1]);
                var middle = (left.From.Side - left.Width / 2f + right.From.Side + right.Width / 2f) / 2f;
                var data = pick.Lanes.Zip(sides, (lane, way) => new LaneData(
                    (way.From.Side - middle) * (isStart ? -1f : 1f),
                    road.GetDirection(lane) == LaneDirection.Forward != isStart
                        ? LaneDirection.Forward : LaneDirection.Backward, lane.Width));
                var line = BrushHand.GetLine(road);
                var at = along == 0f || along == length || _random.Next(4) == 0 ? $"0{(isStart ? "" : " FROM last")}"
                    : FormattableString.Invariant($"{MathF.Round(line.Length * along / length, 1)}");
                Try($"DEFINE point q ON {_editor.GetName(line)} AT {at} "
                    + FormattableString.Invariant($"SIDE {middle} DEFINE template u AS ")
                    + $"{new Template(1f, data.ToArray())} DEFINE road g FROM q, {Write(place)} WITH u"
                    + WriteCurve(pick.Position));
            }

            // There and back again, which nobody can see afterwards.
            private void Drag(Node point)
            {
                if (!point.Segments.OfType<Segment>().Any(line => _editor.Roads.Any(road =>
                    BrushHand.GetLine(road) == line))) return;
                var (before, start) = (Describe(_editor), point.Position);
                for (int i = 0; i < 3; i++) _editor.TryMove(point, start + PickPlace(Vector2.Zero) / 6f);
                if (_editor.TryMove(point, start)) Assert.That(Describe(_editor), Is.EqualTo(before));
                else point.Position = start;
            }

            private void Undo()
            {
                Assert.That(_editor.Undo(), Is.True);
                var (roads, anchor) = _before.Pop();
                Assert.That(Describe(_editor), Is.EqualTo(roads));
                if (_before.Count > 0)
                {
                    if (_brush.Creator.AnchorNode != null) Assert.That(_brush.Creator.AnchorNode, Is.SameAs(anchor).Or
                        .Matches<INode<Vector2>>(node => !node.IsDisposed));
                    return;
                }

                // The first text only had the templates.
                _editor.Run(Templates);
                _before.Push(("", null));
            }
        }
    }
}
