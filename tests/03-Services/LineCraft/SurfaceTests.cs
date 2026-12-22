using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class SurfaceTests
    {
        // Fixture --------------------
        // A surface between the first two axes. With a third one its texture follows that.
        private static Structure CreateSurface(params Line[] axes) => new(new Model(), new CodeRule(blueprint =>
        {
            var surface = blueprint.AddSurface(blueprint.BaseLines[0], blueprint.BaseLines[1]);
            if (blueprint.BaseLines.Count > 2) surface.Along = blueprint.BaseLines[2];
        }), axes);

        private static Surface GetSurface(Structure structure) => structure.Blueprint.Surfaces.Single();

        private static Planar.Segment CreatePolyline(params Vector2[] points)
        {
            var line = new Planar.Segment(
                new Planar.Node(points[0]), new Planar.Node(points[points.Length - 1]), new LegShaper().CreateEntry());
            line.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 1000f;
            foreach (var point in points.Skip(1).Take(points.Length - 2))
                line.ShaperEntry.Handles.Add(new Planar.ControlHandle(point));

            return line;
        }

        private static Line CreateGround(params Vector2[] points) => new(CreatePolyline(points));

        // Every triangle is seen from above, and together they are as large as the area around both lines.
        public static void CheckArea(
            Element element, IReadOnlyList<Vector2> left, IReadOnlyList<Vector2> right, double tolerance = 1e-3d)
        {
            var around = left.Concat(right.Reverse()).ToArray();
            var area = around.Select((point, i) => (point, Next: around[(i + 1) % around.Length]))
                .Sum(each => (double)each.point.Y * each.Next.X - (double)each.point.X * each.Next.Y) / 2d;
            var areas = GetFaces(element).Select(GetArea).ToArray();

            Assert.That(areas, Is.All.GreaterThan(-1e-4f));
            Assert.That(areas.Sum(), Is.EqualTo(area).Within(tolerance));

            static float GetArea(Face face) => Vector3.Cross(
                face.Vertices[1].Position - face.Vertices[0].Position,
                face.Vertices[2].Position - face.Vertices[0].Position).Y / 2f;
        }

        // Areas --------------------
        [Test]
        public void ASurfaceFillsTheAreaBetweenTwoLines()
        {
            var (left, right) = (new[] { new Vector2(0f, 2f), new Vector2(10f, 2f) },
                new[] { new Vector2(0f, -1f), new Vector2(10f, -1f) });
            using var structure = CreateSurface(CreateGround(left), CreateGround(right));

            var element = GetSurface(structure).Element;
            CheckArea(element, left, right);
            Assert.That((GetVertices(element).Length, GetFaces(element).Length), Is.EqualTo((4, 2)));
            Assert.That(GetFaces(element).Select(face => face.Normal), Is.All.EqualTo(Vector3.UnitY));
            Assert.That(GetFaces(element).SelectMany(face => face.Edges).Count(edge => edge.IsBorder), Is.EqualTo(4));

            // Seen from the other side the same area is below.
            using var turned = CreateSurface(CreateGround(right), CreateGround(left));
            Assert.That(
                GetFaces(GetSurface(turned).Element).Select(face => face.Normal), Is.All.EqualTo(-Vector3.UnitY));
        }

        [Test]
        public void LinesCanHaveDifferentBends()
        {
            var left = new[]
            {
                new Vector2(0f, 2f), new Vector2(3f, 2f), new Vector2(5f, 6f), new Vector2(6f, 6f),
                new Vector2(10f, 1f),
            };
            var right = new[] { new Vector2(0f, -1f), new Vector2(4f, -4f), new Vector2(10f, -1f) };
            using var structure = CreateSurface(CreateGround(left), CreateGround(right), CreateGround(Vector2.Zero,
                new Vector2(10f, 0f)));

            var element = GetSurface(structure).Element;
            CheckArea(element, left, right);
            // Both sides have a point wherever one of them has a bend.
            var places = GetVertices(element).GroupBy(vertex => MathF.Round(vertex.Position.X, 3));
            Assert.That(places.Select(group => group.Key), Is.EquivalentTo(new[] { 0f, 3f, 4f, 5f, 6f, 10f }));
            Assert.That(places.Select(group => group.Count()), Is.All.EqualTo(2));
        }

        [Test]
        public void ASideCanStepAside()
        {
            // Both steps have two points beside the same place of the straight line.
            var left = new[]
            {
                new Vector2(0f, 1f), new Vector2(4f, 1f), new Vector2(4f, 3f), new Vector2(8f, 3f), new Vector2(8f, 1f),
                new Vector2(10f, 1f),
            };
            var right = new[] { Vector2.Zero, new Vector2(10f, 0f) };
            using var structure = CreateSurface(CreateGround(left), CreateGround(right), CreateGround(right));
            CheckArea(GetSurface(structure).Element, left, right);

            using var turned = CreateSurface(CreateGround(right), CreateGround(Turn(left)), CreateGround(right));
            CheckArea(GetSurface(turned).Element, right, Turn(left));

            static Vector2[] Turn(Vector2[] points) => points.Select(point => new Vector2(point.X, -point.Y)).ToArray();
        }

        [Test]
        public void LinesCanMeet()
        {
            // They start together, go together for a while and end together.
            var left = new[]
            {
                new Vector2(0f, 0f), new Vector2(2f, 0f), new Vector2(4f, 3f), new Vector2(8f, 0f), new Vector2(9f, 0f),
            };
            var right = new[] { new Vector2(0f, 0f), new Vector2(9f, 0f) };
            using var structure = CreateSurface(CreateGround(left), CreateGround(right), CreateGround(right));

            var element = GetSurface(structure).Element;
            CheckArea(element, left, right);
            Assert.That(GetVertices(element).Length, Is.EqualTo(4));
            Assert.That(element.Polys.Count, Is.EqualTo(1));

            using var empty = CreateSurface(CreateGround(right), CreateGround(right));
            Assert.That(GetSurface(empty).Element.Polys, Is.Empty);
        }

        [TestCase(2f, -3f)]
        [TestCase(1f, 4f)]
        [TestCase(-5f, -2f)]
        public void ASurfaceGoesAroundATurn(float leftSide, float rightSide)
        {
            foreach (var (end, isCurved) in
                from end in new[] { new Vector2(20f, 20f), new Vector2(20f, -20f), new Vector2(35f, 8f) }
                from isCurved in new[] { false, true }
                select (end, isCurved))
            {
                var baseline = CreatePolyline(Vector2.Zero, new Vector2(20f, 0f), end);
                if (isCurved)
                {
                    baseline.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 1f;
                    baseline.ShaperEntry = new Planar.QuadraticBezierShaper().CreateEntry();
                }

                using var shaper = new Planar.OffsetShaper(baseline);
                var (left, right) = (CreateWay(leftSide), CreateWay(rightSide));
                using var structure = CreateSurface(new Line(left), new Line(right), new Line(baseline));

                var element = GetSurface(structure).Element;
                // The left side of the road is the one with the smaller offset.
                if (leftSide < rightSide) CheckArea(element, GetPositions(left), GetPositions(right));
                else Assert.That(GetFaces(element).Select(face => face.Normal.Y), Is.All.LessThan(0f));

                foreach (var face in GetFaces(element))
                    foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                        Assert.That(uv.X, Is.EqualTo(leftSide).Within(1e-3f).Or.EqualTo(rightSide).Within(1e-3f));

                // Both sides turn at the same place of the baseline.
                var turn = GetFaces(element).SelectMany(face => face.UVs).Where(uv => MathF.Abs(uv.Y - 20f) < 1e-3f);
                if (!isCurved)
                    Assert.That(turn.Select(uv => MathF.Round(uv.X, 3)).Distinct(),
                        Is.EquivalentTo(new[] { leftSide, rightSide }));

                Planar.Segment CreateWay(float side)
                {
                    var way = new Planar.Segment(new Planar.Node(), new Planar.Node(), shaper.CreateEntry());
                    way.ShaperEntry.Values[Planar.OffsetShaper.From] = 0f;
                    way.ShaperEntry.Values[Planar.OffsetShaper.To] = baseline.Length;
                    way.ShaperEntry.Values[Planar.OffsetShaper.FromSide] = side;
                    way.ShaperEntry.Values[Planar.OffsetShaper.ToSide] = side;
                    way.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.9f;
                    return way;
                }
            }

            static Vector2[] GetPositions(IReadOnlySegment<Vector2, float> segment) =>
                segment.Hinges.Select(hinge => hinge.Position).ToArray();
        }

        // Textures and settings --------------------
        [Test]
        public void TheTextureFollowsALine()
        {
            using var left = CreateGround(new Vector2(0f, 2f), new Vector2(10f, 4f));
            using var right = CreateGround(new Vector2(0f, -1f), new Vector2(10f, -1f));
            using var along = CreateGround(new Vector2(-5f, 0f), new Vector2(20f, 0f));
            using var structure = CreateSurface(left, right, along);

            var surface = GetSurface(structure);
            foreach (var face in GetFaces(surface.Element))
                foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                    Assert.That(Vector2.Distance(uv, new Vector2(-vertex.Position.Z, vertex.Position.X + 5f)),
                        Is.LessThan(1e-4f));

            surface.Along = right;
            foreach (var face in GetFaces(surface.Element))
                foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                    Assert.That(Vector2.Distance(uv, new Vector2(-1f - vertex.Position.Z, vertex.Position.X)),
                        Is.LessThan(1e-4f));

            // It also follows when only that line changes.
            surface.Along = along;
            ((Planar.Node)along.Segment.From).Position = new Vector2(-7f, 0f);
            foreach (var face in GetFaces(surface.Element))
                foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                    Assert.That(uv.Y, Is.EqualTo(vertex.Position.X + 7f).Within(1e-4f));

            var element = surface.Element;
            along.Dispose();
            Assert.That((surface.IsDisposed, element.IsDisposed, left.IsDisposed), Is.EqualTo((true, true, false)));

            // Without another line it is the left one, whose own points are at U = 0.
            using var plain = CreateSurface(left, right);
            Assert.That(GetSurface(plain).Along, Is.SameAs(left));
            foreach (var face in GetFaces(GetSurface(plain).Element))
                foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                    Assert.That(MathF.Abs(uv.X) < 1e-4f, Is.EqualTo(vertex.Position.Z > 0f));
        }

        [Test]
        public void SettingsChangeTheMesh()
        {
            using var structure = CreateSurface(
                CreateGround(new Vector2(0f, 2f), new Vector2(10f, 2f)),
                CreateGround(Vector2.Zero, new Vector2(10f, 0f)));
            var surface = GetSurface(structure);
            var element = surface.Element;
            var reports = 0;
            structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            surface.Height = 0.5f;
            Assert.That(GetVertices(element).Select(vertex => vertex.Position.Y), Is.All.EqualTo(0.5f));
            surface.Material = 3;
            Assert.That(GetFaces(element).Select(face => face.Material), Is.All.EqualTo(3));
            (surface.Height, surface.Material, surface.Along) = (0.5f, 3, surface.Along);
            Assert.That(reports, Is.EqualTo(2));

            Assert.Throws<ArgumentOutOfRangeException>(() => surface.Height = float.NaN);
            Assert.Throws<ArgumentOutOfRangeException>(() => surface.Material = -1);
            Assert.Throws<ArgumentNullException>(() => surface.Along = null);
            Assert.Throws<ArgumentException>(
                () => structure.Blueprint.AddSurface(structure.Axes[0], structure.Axes[0]));

            surface.Dispose();
            Assert.That((structure.Blueprint.Surfaces.Count, element.IsDisposed), Is.EqualTo((0, true)));
            Assert.Throws<ObjectDisposedException>(() => surface.Height = 1f);
            Assert.DoesNotThrow(() => ((Planar.Segment)structure.Axes[0].Segment).ShaperEntry.Handles.Add(
                new Planar.ControlHandle(new Vector2(5f, 3f))));
        }

        // Updates --------------------
        [Test]
        public void ASurfaceFollowsItsLines()
        {
            var baseline = new Planar.Segment(new Planar.Node(), new Planar.Node(new Vector2(10f, 0f)));
            using var shaper = new Planar.OffsetShaper(baseline);
            using var structure = CreateSurface(CreateWay(-2f), CreateWay(3f), new Line(baseline));
            var element = GetSurface(structure).Element;
            var vertices = GetVertices(element);
            var reports = 0;
            structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            // One change of the baseline moves everything, and the mesh keeps its parts.
            using (structure.Edit()) ((Planar.Node)baseline.To).Position = new Vector2(0f, 10f);
            Assert.That(reports, Is.EqualTo(1));
            Assert.That(GetVertices(element), Is.EqualTo(vertices));
            CheckArea(element, new[] { new Vector2(-2f, 0f), new Vector2(-2f, 10f) },
                new[] { new Vector2(3f, 0f), new Vector2(3f, 10f) });

            // Without a line there is nothing between.
            ((Planar.Node)baseline.To).Position = Vector2.Zero;
            Assert.That(element.Polys, Is.Empty);
            ((Planar.Node)baseline.To).Position = new Vector2(10f, 0f);
            Assert.That(GetFaces(element).Length, Is.EqualTo(2));

            structure.Axes[1].Dispose();
            Assert.That((structure.Blueprint.IsDisposed, element.IsDisposed), Is.EqualTo((true, true)));

            Line CreateWay(float side)
            {
                var way = new Planar.Segment(new Planar.Node(), new Planar.Node(), shaper.CreateEntry());
                way.ShaperEntry.Values[Planar.OffsetShaper.From] = 0f;
                way.ShaperEntry.Values[Planar.OffsetShaper.To] = 10f;
                way.ShaperEntry.Values[Planar.OffsetShaper.FromSide] = side;
                way.ShaperEntry.Values[Planar.OffsetShaper.ToSide] = side;
                way.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 1000f;
                return new Line(way);
            }
        }

        [Test]
        public void AMeshThatWasChangedIsFilledAgain()
        {
            var (left, right) = (new[] { new Vector2(0f, 2f), new Vector2(10f, 2f) },
                new[] { Vector2.Zero, new Vector2(5f, -1f), new Vector2(10f, 0f) });
            using var structure = CreateSurface(CreateGround(left), CreateGround(right));
            var surface = GetSurface(structure);

            GetFaces(surface.Element)[0].Dispose();
            surface.Height = 1f;
            CheckArea(surface.Element, left, right);

            surface.Element.Dispose();
            surface.Height = 2f;
            Assert.That(surface.Element.IsDisposed, Is.False);
            CheckArea(surface.Element, left, right);
        }
    }
}
