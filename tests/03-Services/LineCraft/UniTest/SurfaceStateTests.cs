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
    public class SurfaceStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomSurfaceEdits(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[]
            {
                "MoveNode", "BendLeg", "StraightenLeg", "AddLeg", "RemoveLeg", "Touch", "ChangeSettings", "RemoveMesh",
            }, history =>
            {
                using var run = new Run();
                run.Verify(history);
            }), seed);

        // Two sides that only go forward. Whatever happened to them, the surface fills the area between them, and looks
        // like one that is made there.
        private class Run : IDisposable
        {
            private readonly Side[] _sides = { new(2f), new(-2f) };
            private readonly Line _along = new(
                new Planar.Segment(new Planar.Node(new Vector2(-5f, 0f)), new Planar.Node(new Vector2(60f, 0f))));
            private readonly Structure _structure;
            private Random _random = new(0);

            private class Side
            {
                public float Offset { get; }
                public List<Planar.Node> Nodes { get; } = new();
                public List<Planar.Segment> Legs { get; } = new();
                public PlanarRoute Route { get; } = new();
                public Line Line { get; }


                public Side(float offset)
                {
                    Offset = offset;
                    Nodes.Add(new Planar.Node(new Vector2(0f, offset)));
                    AddLeg();
                    Line = new Line(Route);
                }

                public void AddLeg()
                {
                    Nodes.Add(new Planar.Node(new Vector2(Nodes.Count * 10f, Offset)));
                    var leg = new Planar.Segment(
                        Nodes[Nodes.Count - 2], Nodes[Nodes.Count - 1], new LegShaper().CreateEntry());
                    leg.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 4f;
                    Legs.Add(leg);
                    Route.Append(new PlanarView(leg, true));
                }

                public void RemoveLeg()
                {
                    var leg = Legs[Legs.Count - 1];
                    Route.Remove(leg);
                    leg.Dispose();
                    Legs.RemoveAt(Legs.Count - 1);
                    Nodes.RemoveAt(Nodes.Count - 1);
                }

                public Vector2[] GetPositions() =>
                    Legs.SelectMany(leg => leg.Hinges.Select(hinge => hinge.Position)).ToArray();
            }


            public Run() => _structure = CreateStructure(new Model(), _sides[0].Line, _sides[1].Line);

            private Structure CreateStructure(Model model, Line left, Line right, Surface settings = null) =>
                new(model, new CodeRule(blueprint =>
                {
                    var surface = blueprint.AddSurface(left, right);
                    surface.Along = _along;
                    if (settings != null)
                        (surface.Height, surface.Material) = (settings.Height, settings.Material);
                }), left, right);

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    Apply(history[step]);
                }

                // Earlier steps were verified when they were the last ones.
                var surface = _structure.Blueprint.Surfaces.Single();
                // A line goes straight through a bend that is hardly one, which can make a small difference.
                SurfaceTests.CheckArea(surface.Element, _sides[0].GetPositions(), _sides[1].GetPositions(), 0.1d);
                foreach (var face in GetFaces(surface.Element))
                {
                    Assert.That(face.Material, Is.EqualTo(surface.Material));
                    Assert.That(face.Vertices.Select(vertex => vertex.Position.Y), Is.All.EqualTo(surface.Height));
                }

                using var model = new Model();
                using var left = new Line(_sides[0].Route);
                using var right = new Line(_sides[1].Route);
                using var expected = CreateStructure(model, left, right, surface);
                CheckLikeNew(_structure, expected);
            }

            private void Apply(string action)
            {
                var side = _sides[_random.Next(2)];
                var surface = _structure.Blueprint.Surfaces.Single();
                var number = _random.Next(side.Nodes.Count);
                var leg = side.Legs[_random.Next(side.Legs.Count)];

                if (action == "MoveNode") side.Nodes[number].Position = GetPosition(side, number);
                else if (action == "Touch")
                {
                    // Both sides meet there.
                    foreach (var each in _sides) each.Nodes[number].Position = new Vector2(number * 10f, 0f);
                }
                else if (action == "BendLeg" && leg.ShaperEntry.Handles.Count < 2)
                {
                    var start = side.Legs.IndexOf(leg) * 10f + 3.5f + 2.5f * leg.ShaperEntry.Handles.Count;
                    var place = new Vector2(start + _random.NextSingle(), GetHeight(side));
                    leg.ShaperEntry.Handles.Add(new Planar.ControlHandle(place));
                }
                else if (action == "StraightenLeg") leg.ShaperEntry.Handles.Clear();
                else if (action == "AddLeg" && side.Legs.Count < 4)
                    foreach (var each in _sides) each.AddLeg();
                else if (action == "RemoveLeg" && side.Legs.Count > 1)
                    foreach (var each in _sides) each.RemoveLeg();
                else if (action == "ChangeSettings")
                {
                    surface.Height = _random.Next(3);
                    surface.Material = _random.Next(3);
                }
                else if (action == "RemoveMesh")
                {
                    surface.Element.Dispose();
                    side.Nodes[number].Position += new Vector2(0f, side.Offset * 0.1f);
                }
            }

            // Each Node stays in its own part, so that the sides never cross or go back.
            private Vector2 GetPosition(Side side, int number) =>
                new(number * 10f + _random.NextSingle() * 4f - 2f, GetHeight(side));

            private float GetHeight(Side side) => side.Offset * (0.5f + _random.Next(8) / 4f);

            public void Dispose()
            {
                _structure.Model.Dispose();
                _along.Dispose();

                foreach (var side in _sides)
                {
                    side.Line.Dispose();
                    side.Route.Dispose();
                    foreach (var leg in side.Legs) leg.Dispose();
                    foreach (var node in side.Nodes) node.Dispose();
                }
            }
        }
    }
}
