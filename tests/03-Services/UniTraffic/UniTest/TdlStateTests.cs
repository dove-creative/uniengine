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
    [TestFixture, Category("UniTraffic")]
    public class TdlStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomTexts(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Road", "Road on", "Split", "Click", "Move", "Drop", "Template", "Drag", "Undo" },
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
                CheckSentences(_editor);
            }

            // Changes --------------------
            private void Change(string action)
            {
                var points = _editor.Names.Where(name => _editor.Find(name) is { Count: 1 } things && things[0] is Node)
                    .OrderBy(name => name).ToArray();
                var roads = _editor.Roads.Select(road => _editor.GetName(BrushHand.GetLine(road))).ToArray();
                var (point, road) = (Pick(points), Pick(roads));

                if (action == "Undo") Undo();
                else if (action == "Click") Click(road);
                else if (action == "Drag" && point != null) Drag((Node)_editor.Find(point)[0]);
                else if (action == "Template")
                    Try($"DEFINE template {Pick(new[] { "two", "four", "one" })} AS {Pick(_templates)}");
                else if (action.StartsWith("Road") && roads.Length < MaxRoads)
                {
                    var start = action == "Road on" ? point : null;
                    var from = start == null ? Vector2.Zero : ((Node)_editor.Find(start)[0]).Position;
                    var end = _random.Next(4) == 0 && point != start ? point : Write(PickPlace(from));
                    Try($"DEFINE road {Pick(new[] { "a", "b", "c" })} FROM {start ?? Write(PickPlace(from))}, {end} "
                        + $"WITH {Pick(new[] { "two", "four", "one" })}");
                }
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

            // What the Brush says before is what the text can do.
            private void Click(string road)
            {
                if (_random.Next(4) == 0 && _brush.Creator.AnchorNode != null) _brush.Creator.Cancel();
                var line = road == null || _random.Next(2) == 0
                    ? null : BrushHand.GetLine(_editor.FindRoads(road).Single());
                var place = PickPlace(Vector2.Zero);
                if (line != null) place = Vector2.Lerp(line.From.Position, line.To.Position, _random.NextSingle());
                _pointed = new Detection<Vector2>(place, segment: line);
                _brush.Creator.Update();
                var (before, anchor, canDraw) = (Describe(_editor), _brush.Creator.AnchorNode, _brush.CanDraw);
                var count = _editor.Sentences.Count;

                Assert.That(_brush.Creator.TryConfirm(out _), Is.EqualTo(canDraw || anchor == null && line == null));
                if (_editor.Sentences.Count > count) _before.Push((before, anchor));
                else Assert.That(Describe(_editor), Is.EqualTo(before));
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
