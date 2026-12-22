using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using PlanarRoute = BlackThunder.GeoSystem.RouteSystem.Planar.Route;
using PlanarView = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentView;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class AreaStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomAreaEdits(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[]
            {
                "MoveNode", "BendLeg", "StraightenLeg", "Twist", "Untwist", "Open", "ChangeSettings", "RemoveMesh",
            }, history =>
            {
                using var run = new Run();
                run.Verify(history);
            }), seed);

        // A border around one place. Each Node stays in its own direction from there, so that the line never crosses
        // itself unless two Nodes change places.
        private class Run : IDisposable
        {
            private const int Count = 6;
            private readonly Planar.Node[] _nodes;
            private readonly List<Planar.Segment> _legs = new();
            private readonly PlanarRoute _route = new();
            private readonly Line _line;
            private readonly Structure _structure;
            private bool _isTwisted;
            private bool _isOpen;
            private Random _random = new(0);


            public Run()
            {
                _nodes = Enumerable.Range(0, Count).Select(i => new Planar.Node(GetPlace(i, 10f))).ToArray();
                for (int i = 0; i < Count; i++)
                {
                    _legs.Add(new Planar.Segment(_nodes[i], _nodes[(i + 1) % Count], new LegShaper().CreateEntry()));
                    _legs[i].ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 3f;
                    _route.Append(new PlanarView(_legs[i], true));
                }

                _line = new Line(_route);
                _structure = CreateStructure(new Model(), _line, 0f, 0);
            }

            private static Structure CreateStructure(Model model, Line line, float height, int material) =>
                new(model, new CodeRule(blueprint =>
                {
                    var area = blueprint.AddArea(line);
                    (area.Height, area.Material) = (height, material);
                }), line);

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    Apply(history[step]);
                }

                // Earlier steps were verified when they were the last ones.
                var area = _structure.Blueprint.Areas.Single();
                var element = area.Element;
                if (_isTwisted || _isOpen) Assert.That(element.Polys, Is.Empty);
                else
                {
                    var around = _legs.SelectMany(leg => leg.Hinges.Skip(1).Select(hinge => hinge.Position)).ToArray();
                    var size = around.Select((point, i) => (point, Next: around[(i + 1) % around.Length]))
                        .Sum(each => (double)each.point.X * each.Next.Y - (double)each.point.Y * each.Next.X) / 2d;
                    // A line goes straight through a bend that is hardly one, which can make a small difference.
                    AreaTests.CheckArea(element, Math.Abs(size), 0.1d);
                }

                foreach (var face in GetFaces(element))
                {
                    Assert.That(face.Material, Is.EqualTo(area.Material));
                    Assert.That(face.Vertices.Select(vertex => vertex.Position.Y), Is.All.EqualTo(area.Height));
                }

                using var model = new Model();
                using var line = new Line(_route);
                using var expected = CreateStructure(model, line, area.Height, area.Material);
                CheckLikeNew(_structure, expected);
            }

            private void Apply(string action)
            {
                var area = _structure.Blueprint.Areas.Single();
                var number = _random.Next(Count);

                if (action == "MoveNode") MoveNode(number);
                else if (action == "BendLeg")
                {
                    var handles = _legs[number].ShaperEntry.Handles;
                    if (handles.Count > 0) return;
                    handles.Add(new Planar.ControlHandle(GetPlace(number + 0.5f, 6f + _random.Next(8))));
                }
                else if (action == "StraightenLeg") _legs[number].ShaperEntry.Handles.Clear();
                else if (action is "Twist" or "Untwist")
                {
                    if (_isTwisted == (action == "Twist")) return;
                    // Opposite corners change places.
                    _isTwisted = !_isTwisted;
                    foreach (var leg in _legs) leg.ShaperEntry.Handles.Clear();
                    for (int i = 0; i < Count; i++) MoveNode(i);
                }
                else if (action == "Open")
                {
                    _isOpen = !_isOpen;
                    if (_isOpen) _route.Remove(_legs[Count - 1]);
                    else _route.Append(new PlanarView(_legs[Count - 1], true));
                }
                else if (action == "ChangeSettings") (area.Height, area.Material) = (_random.Next(3), _random.Next(3));
                else if (action == "RemoveMesh")
                {
                    area.Element.Dispose();
                    MoveNode(number);
                }
            }

            private void MoveNode(int number)
            {
                var place = _isTwisted && number % 3 == 0 ? (number + 3) % Count : number;
                _nodes[number].Position = GetPlace(place, 8f + _random.NextSingle() * 4f);
            }

            private static Vector2 GetPlace(float number, float distance)
            {
                var angle = -number * MathF.PI * 2f / Count;
                return new Vector2(30f + MathF.Cos(angle) * distance, -20f + MathF.Sin(angle) * distance);
            }

            public void Dispose()
            {
                _structure.Model.Dispose();
                _line.Dispose();
                _route.Dispose();
                foreach (var leg in _legs) leg.Dispose();
                foreach (var node in _nodes) node.Dispose();
            }
        }
    }
}
