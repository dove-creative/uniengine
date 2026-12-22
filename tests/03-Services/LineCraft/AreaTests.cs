using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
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
    public class AreaTests
    {
        // Fixture --------------------
        // Straight legs from corner to corner and back to the first one, some of them in the other direction.
        private class Border
        {
            public Planar.Node[] Nodes { get; }
            public Planar.Segment[] Legs { get; }
            public Line Line { get; }


            public Border(params Vector2[] corners)
            {
                Nodes = corners.Select(corner => new Planar.Node(corner)).ToArray();
                Legs = Nodes.Select((node, i) =>
                {
                    var next = Nodes[(i + 1) % Nodes.Length];
                    return i % 2 == 0 ? new Planar.Segment(node, next) : new Planar.Segment(next, node);
                }).ToArray();

                var route = new PlanarRoute();
                for (int i = 0; i < Legs.Length; i++) route.Append(new PlanarView(Legs[i], i % 2 == 0));
                Line = new Line(route);
            }
        }

        private static Structure CreateArea(Line border) =>
            new(new Model(), new CodeRule(blueprint => blueprint.AddArea(blueprint.BaseLines[0])), border);

        private static Area GetArea(Structure structure) => structure.Blueprint.Areas.Single();

        // Every triangle is seen from above, and together they are as large as they should be.
        public static void CheckArea(Element element, double area, double tolerance = 1e-3d)
        {
            var areas = GetFaces(element).Select(face => Vector3.Cross(
                face.Vertices[1].Position - face.Vertices[0].Position,
                face.Vertices[2].Position - face.Vertices[0].Position).Y / 2d).ToArray();
            Assert.That(areas, Is.All.GreaterThan(-1e-4d));
            Assert.That(areas.Sum(), Is.EqualTo(area).Within(tolerance));
        }

        private static readonly Vector2[] _hook =
        {
            new(0f, 0f), new(0f, 6f), new(8f, 6f), new(8f, 4f), new(2f, 4f), new(2f, 2f), new(8f, 2f), new(8f, 0f),
        };

        // Areas --------------------
        [TestCase(false)]
        [TestCase(true)]
        public void AnAreaFillsTheInsideOfALine(bool isTurned)
        {
            using var structure = CreateArea(new Border(isTurned ? _hook.Reverse().ToArray() : _hook).Line);
            var element = GetArea(structure).Element;

            CheckArea(element, 36d);
            Assert.That((GetVertices(element).Length, GetFaces(element).Length), Is.EqualTo((8, 6)));
            Assert.That(GetFaces(element).Select(face => face.Normal), Is.All.EqualTo(Vector3.UnitY));
            Assert.That(GetVertices(element).Select(vertex => vertex.Position),
                Is.EquivalentTo(_hook.Select(corner => new Vector3(corner.X, 0f, corner.Y))));
            Assert.That(GetFaces(element).SelectMany(face => face.Edges).Count(edge => edge.IsBorder), Is.EqualTo(8));
        }

        [Test]
        public void CurvesCanGoAroundAnArea()
        {
            // Four quarters of a circle, as far as a quadratic curve can be one.
            var corners = new Vector2[] { new(5f, 0f), new(0f, 5f), new(-5f, 0f), new(0f, -5f) };
            var nodes = corners.Select(corner => new Planar.Node(corner)).ToArray();
            var route = new PlanarRoute();

            for (int i = 0; i < 4; i++)
            {
                var curve = new Planar.Segment(
                    nodes[i], nodes[(i + 1) % 4], new Planar.QuadraticBezierShaper().CreateEntry());
                curve.ShaperEntry.Handles.Add(new Planar.ControlHandle(corners[i] + corners[(i + 1) % 4]));
                curve.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.1f;
                route.Append(new PlanarView(curve, true));
            }

            // Each quarter leaves a third of its square free.
            using var structure = CreateArea(new Line(route));
            CheckArea(GetArea(structure).Element, 4d * 25d * 5d / 6d, 0.05d);
        }

        [Test]
        public void TheGroundMayRiseAndFall()
        {
            var corners = new[] { new Vector3(0f, 1f, 0f), new Vector3(0f, 2f, 5f), new Vector3(5f, 4f, 5f),
                new Vector3(5f, 0f, 0f) };
            using var structure = CreateArea(CreateLine(corners.Append(corners[0]).ToArray()));
            CheckArea(GetArea(structure).Element, 25d);
            Assert.That(GetVertices(GetArea(structure).Element).Select(vertex => vertex.Position),
                Is.EquivalentTo(corners));
        }

        [Test]
        public void OnlyALineThatComesBackHasAnInside()
        {
            var nodes = _hook.Take(4).Select(corner => new Planar.Node(corner)).ToArray();
            var route = new PlanarRoute();
            for (int i = 0; i < 3; i++)
                route.Append(new PlanarView(new Planar.Segment(nodes[i], nodes[i + 1]), true));
            using var structure = CreateArea(new Line(route));
            Assert.That(GetArea(structure).Element.Polys, Is.Empty);

            var last = new Planar.Segment(nodes[3], nodes[0]);
            route.Append(new PlanarView(last, true));
            CheckArea(GetArea(structure).Element, 8d * 6d - 8d * 4d / 2d);

            route.Remove(last);
            Assert.That(GetArea(structure).Element.Polys, Is.Empty);
        }

        // Updates --------------------
        [Test]
        public void AnAreaIsEmptyWhileItsLineCrossesItself()
        {
            var border = new Border(Vector2.Zero, new Vector2(0f, 4f), new Vector2(4f, 4f), new Vector2(4f, 0f));
            using var structure = CreateArea(border.Line);
            var element = GetArea(structure).Element;
            var vertices = GetVertices(element);

            // The mesh keeps its parts when only the places are others.
            border.Nodes[2].Position = new Vector2(5f, 5f);
            CheckArea(element, 20d);
            Assert.That(GetVertices(element), Is.EqualTo(vertices));

            border.Nodes[2].Position = new Vector2(2f, -4f);
            Assert.That(element.Polys, Is.Empty);
            border.Nodes[2].Position = new Vector2(4f, 4f);
            CheckArea(element, 16d);

            // Everything on one line has no inside, either.
            border.Nodes[2].Position = new Vector2(0f, 2f);
            border.Nodes[3].Position = new Vector2(0f, 1f);
            Assert.That(element.Polys, Is.Empty);

            var area = GetArea(structure);
            border.Legs[1].Dispose();
            Assert.That((area.IsDisposed, element.IsDisposed), Is.EqualTo((true, true)));
        }

        [Test]
        public void AMeshThatWasChangedIsFilledAgain()
        {
            using var structure = CreateArea(new Border(_hook).Line);
            var area = GetArea(structure);

            GetFaces(area.Element)[2].Dispose();
            area.Height = 1f;
            CheckArea(area.Element, 36d);

            area.Element.Dispose();
            area.Height = 2f;
            Assert.That(area.Element.IsDisposed, Is.False);
            CheckArea(area.Element, 36d);
        }

        // Textures and settings --------------------
        [Test]
        public void TheTextureStartsWithTheLine()
        {
            // The line starts toward +Y, so the way to the right is +X. Around to the left it starts toward +X, and the
            // right is -Y.
            CheckTexture(new[] { new Vector2(2f, 1f), new Vector2(2f, 4f), new Vector2(7f, 4f), new Vector2(7f, 1f) },
                position => new Vector2(position.X - 2f, position.Z - 1f));
            CheckTexture(new[] { new Vector2(2f, 1f), new Vector2(7f, 1f), new Vector2(7f, 4f), new Vector2(2f, 4f) },
                position => new Vector2(1f - position.Z, position.X - 2f));

            void CheckTexture(Vector2[] corners, Func<Vector3, Vector2> getUV)
            {
                using var structure = CreateArea(new Border(corners).Line);
                foreach (var face in GetFaces(GetArea(structure).Element))
                    foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                        Assert.That(Vector2.Distance(uv, getUV(vertex.Position)), Is.LessThan(1e-4f));
            }
        }

        [Test]
        public void SettingsChangeTheMesh()
        {
            var border = new Border(_hook);
            using var structure = CreateArea(border.Line);
            var area = GetArea(structure);
            var element = area.Element;
            var reports = 0;
            structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            area.Height = 0.5f;
            Assert.That(GetVertices(element).Select(vertex => vertex.Position.Y), Is.All.EqualTo(0.5f));
            area.Material = 3;
            Assert.That(GetFaces(element).Select(face => face.Material), Is.All.EqualTo(3));
            (area.Height, area.Material) = (0.5f, 3);
            Assert.That((reports, area.Border), Is.EqualTo((2, border.Line)));

            Assert.Throws<ArgumentOutOfRangeException>(() => area.Height = float.PositiveInfinity);
            Assert.Throws<ArgumentOutOfRangeException>(() => area.Material = -1);
            Assert.Throws<ArgumentNullException>(() => structure.Blueprint.AddArea(null));

            area.Dispose();
            Assert.That((structure.Blueprint.Areas.Count, element.IsDisposed), Is.EqualTo((0, true)));
            Assert.Throws<ObjectDisposedException>(() => area.Height = 1f);
            Assert.DoesNotThrow(() => border.Nodes[0].Position = new Vector2(-1f, 0f));

            var second = structure.Blueprint.AddArea(border.Line);
            // The corner that moved aside adds a triangle.
            CheckArea(second.Element, 36d + 3d);
            border.Line.Dispose();
            Assert.That((structure.Blueprint.IsDisposed, second.IsDisposed), Is.EqualTo((true, true)));
        }
    }
}
