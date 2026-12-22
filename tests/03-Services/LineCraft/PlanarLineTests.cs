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
using PlanarRoute = BlackThunder.GeoSystem.RouteSystem.Planar.Route;
using PlanarView = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentView;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class PlanarLineTests
    {
        private static Planar.Segment CreateCurve(IShaper<Vector2> shaper, float length, params Vector2[] points)
        {
            var curve = new Planar.Segment(
                new Planar.Node(points[0]), new Planar.Node(points[points.Length - 1]), shaper.CreateEntry());
            curve.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = length;
            foreach (var point in points.Skip(1).Take(points.Length - 2))
                curve.ShaperEntry.Handles.Add(new Planar.ControlHandle(point));

            return curve;
        }

        // Places --------------------
        [Test]
        public void APlanarSegmentLiesOnTheGround()
        {
            var to = new Planar.Node(new Vector2(1f, 6f));
            using var line = new Line(new Planar.Segment(new Planar.Node(new Vector2(1f, 2f)), to));
            line.Divide(2);

            Assert.That(line.Points.Select(point => point.Position), Is.EqualTo(new[]
            {
                new Vector3(1f, 0f, 2f), new Vector3(1f, 0f, 4f), new Vector3(1f, 0f, 6f),
            }));
            Assert.That((line.Length, line.Up), Is.EqualTo((4f, Vector3.UnitY)));

            to.Position = new Vector2(9f, 2f);
            Assert.That(line.Points[1].Position, Is.EqualTo(new Vector3(5f, 0f, 2f)));
            Assert.That(line.Points[1].Direction, Is.EqualTo(Vector3.UnitX));
        }

        [Test]
        public void TheRightOfASegmentIsTheRightOfItsLine()
        {
            var directions = new[] { Vector2.UnitX, Vector2.UnitY, new Vector2(-3f, 2f), new Vector2(1f, -5f) };
            foreach (var direction in directions)
            {
                var segment = new Planar.Segment(new Planar.Node(), new Planar.Node(direction * 4f));
                using var shaper = new Planar.OffsetShaper(segment);
                var beside = new Planar.Segment(new Planar.Node(), new Planar.Node(), shaper.CreateEntry());
                beside.ShaperEntry.Values[Planar.OffsetShaper.From] = 0f;
                beside.ShaperEntry.Values[Planar.OffsetShaper.To] = segment.Length;
                beside.ShaperEntry.Values[Planar.OffsetShaper.FromSide] = 2f;
                beside.ShaperEntry.Values[Planar.OffsetShaper.ToSide] = 2f;

                // A bar whose section lies to the right is around the line beside it.
                using var line = new Line(segment);
                using var expected = new Line(beside);
                var section = new Section(new Vector2(1.9f, 0f), new Vector2(2.1f, 0f), new Vector2(2f, 0.2f));
                var centered = new Section(new Vector2(-0.1f, 0f), new Vector2(0.1f, 0f), new Vector2(0f, 0.2f));
                using var structure = new Structure(new Model(), new BeamRule(section), line);
                using var other = new Structure(new Model(), new BeamRule(centered), expected);

                var positions = GetVertices(structure.Blueprint.Shapes[0].Element).Select(vertex => vertex.Position);
                var others = GetVertices(other.Blueprint.Shapes[0].Element).Select(vertex => vertex.Position).ToArray();
                foreach (var position in positions)
                    Assert.That(others.Min(each => Vector3.Distance(each, position)), Is.LessThan(1e-4f));
            }
        }

        [Test]
        public void NodesOfAPlanarRouteAreCorners()
        {
            var nodes = new[] { Vector2.Zero, new Vector2(3f, 0f), new Vector2(3f, 4f) }
                .Select(position => new Planar.Node(position)).ToArray();
            var route = new PlanarRoute();
            route.Append(new PlanarView(new Planar.Segment(nodes[0], nodes[1]), true));
            route.Append(new PlanarView(new Planar.Segment(nodes[2], nodes[1]), false));
            using var line = new Line(route);

            Assert.That(line.Points.Select(point => (point.Position, point.IsCorner, point.Origin)), Is.EqualTo(new[]
            {
                (Vector3.Zero, false, PointOrigin.End), (new Vector3(3f, 0f, 0f), true, PointOrigin.Corner),
                (new Vector3(3f, 0f, 4f), false, PointOrigin.End),
            }));
        }

        [Test]
        public void OnlyPointsInSpaceHaveAHold()
        {
            using var line = new Line(new Planar.Segment(new Planar.Node(), new Planar.Node(Vector2.UnitX)));
            var point = line.AddPoint(new Location(0.5f));
            Assert.Throws<InvalidOperationException>(() => _ = point.Hold);
            Assert.DoesNotThrow(() => point.Location = new Location(0.7f));
            point.Dispose();
            Assert.Throws<ObjectDisposedException>(() => _ = point.Hold);
        }

        // Curves --------------------
        [Test]
        public void ABendInACurveIsNoCorner()
        {
            var curve = CreateCurve(
                new Planar.QuadraticBezierShaper(), 0.5f, Vector2.Zero, new Vector2(5f, 0f), new Vector2(5f, 5f));
            using var line = new Line(curve);
            Assert.That(line.Length, Is.EqualTo(curve.Length).Within(1e-3f));
            Assert.That(line.Points.Count, Is.EqualTo(2));

            foreach (var location in new[] { 0.1f, 0.5f, 0.83f })
            {
                var point = line.AddPoint(new Location(location, LocationKind.Rate));
                Assert.That(curve.TryGetTransform(point.Location, out var position, out _), Is.True);
                CheckNear(point.Position, new Vector3(position.X, 0f, position.Y), 1e-3f);
                Assert.That(point.IsCorner, Is.False);
            }

            // Only the curve between both ends changes.
            var updates = 0;
            line.EventHub.Connect(this).OnUpdatedWhen(LineEvents.Points, () => updates++);
            curve.ShaperEntry.Handles[0].Position = new Vector2(0f, 5f);
            Assert.That(updates, Is.EqualTo(1));
        }

        [Test]
        public void ACurveCanLieInARouteInEitherDirection()
        {
            foreach (var isForward in new[] { true, false })
            {
                var points = new[]
                {
                    new Vector2(2f, 0f), new Vector2(5f, 1f), new Vector2(9f, 6f), new Vector2(9f, 8f),
                };
                var curve = CreateCurve(
                    new LegShaper(), 100f, isForward ? points : points.Reverse().ToArray());
                var start = (Planar.Node)(isForward ? curve.From : curve.To);
                var route = new PlanarRoute();
                route.Append(new PlanarView(new Planar.Segment(new Planar.Node(), start), true));
                route.Append(new PlanarView(curve, isForward));
                using var line = new Line(route);

                var length = 2f + Vector2.Distance(points[0], points[1]);
                var bend = line.AddPoint(new Location(length));
                CheckNear(bend.Position, new Vector3(5f, 0f, 1f));
                Assert.That(
                    line.Length, Is.EqualTo(length + Vector2.Distance(points[1], points[2]) + 2f).Within(1e-4f));
                Assert.That(line.Points.Count(point => point.IsCorner), Is.EqualTo(1));
            }
        }

        [Test]
        public void ABarFollowsACurve()
        {
            const float Radius = 10f;
            var points = Enumerable.Range(0, 31).Select(i => MathF.PI / 2f * i / 30f)
                .Select(angle => new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * Radius).ToArray();
            var curve = CreateCurve(new LegShaper(), 100f, points);
            using var line = new Line(curve);
            using var structure = new Structure(
                new Model(), new BeamRule(Section.Rectangle(0.4f, 0.2f), Corner.Block(0.1f)), line);

            // A ring at every bend and no block, because there is no Node.
            var bar = structure.Blueprint.Shapes.Single().Element;
            CheckSolid(bar);
            Assert.That((GetVertices(bar).Length, bar.Polys.Count), Is.EqualTo((31 * 4, 1)));
            Assert.That(GetVolume(bar), Is.EqualTo(0.4f * 0.2f * line.Length).Within(1e-3f));
            foreach (var vertex in GetVertices(bar))
                Assert.That(vertex.Position.Length(), Is.EqualTo(Radius).Within(0.25f));

            // The curve goes back when the Handles do.
            var before = Describe(bar);
            var handle = curve.ShaperEntry.Handles[14];
            var place = handle.Position;
            handle.Position *= 1.1f;
            Assert.That(Describe(bar), Is.Not.EqualTo(before));
            handle.Position = place;
            Assert.That(Describe(bar), Is.EqualTo(before));
            handle.Dispose();
            Assert.That((line.Points.Count, bar.Polys.Count), Is.EqualTo((0, 0)));
        }

        // Behind a corner the curve bends a little at once, or by as much again as the corner does.
        [TestCase(0.004f, 0.01f, 3)]
        [TestCase(0.004f, 0.5f, 3)]
        [TestCase(1f, 0.01f, 4)]
        [TestCase(1f, 0.5f, 4)]
        public void ABendRightBesideACornerDoesNotFoldTheBar(float gap, float turn, int rings)
        {
            var corner = new Planar.Node(new Vector2(5f, 0f));
            var direction = new Vector2(0.6f, 0.8f);
            var bend = corner.Position + direction * gap;
            var end = bend + new Vector2(
                direction.X * MathF.Cos(turn) - direction.Y * MathF.Sin(turn),
                direction.X * MathF.Sin(turn) + direction.Y * MathF.Cos(turn)) * 5f;
            var curve = new Planar.Segment(corner, new Planar.Node(end), new LegShaper().CreateEntry());
            curve.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 100f;
            curve.ShaperEntry.Handles.Add(new Planar.ControlHandle(bend));
            var route = new PlanarRoute();
            route.Append(new PlanarView(new Planar.Segment(new Planar.Node(), corner), true));
            route.Append(new PlanarView(curve, true));

            using var line = new Line(route);
            using var structure = new Structure(
                new Model(), new BeamRule(Section.Rectangle(0.4f, 0.2f), Corner.Mitered), line);
            var bar = structure.Blueprint.Shapes.Single().Element;

            CheckSolid(bar);
            Assert.That(GetVertices(bar).Length, Is.EqualTo(rings * 4));
            Assert.That(GetVolume(bar), Is.EqualTo(0.4f * 0.2f * line.Length).Within(1e-3f));
            // Seen from above, the top lies next to itself everywhere.
            var top = GetFaces(bar).Where(face => face.Normal.Y > 0.5f).ToArray();
            Assert.That(top.Sum(GetArea), Is.EqualTo(0.4f * line.Length).Within(5e-3f));
            Assert.That(top.Length, Is.EqualTo((rings - 1) * 2));

            static float GetArea(Face face) => Vector3.Cross(
                face.Vertices[1].Position - face.Vertices[0].Position,
                face.Vertices[2].Position - face.Vertices[0].Position).Length() / 2f;
        }

        [Test]
        public void LinesBesideACurveHaveTheSameBends()
        {
            var curve = CreateCurve(
                new LegShaper(), 100f, Vector2.Zero, new Vector2(4f, 0f), new Vector2(4f, 6f));
            using var line = new Line(curve);
            line.AddPoints(2f, 6f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            var beam = new BeamRule(Section.Rectangle(0.1f, 0.1f));
            using var structure = new Structure(new Model(), new GridRule(beam, beam), line, up);

            // The bend has no post of its own.
            Assert.That((structure.GetBars(line).Length, structure.GetBars(up).Length), Is.EqualTo((2, 4)));
            foreach (var rail in structure.GetMeshes(line)) CheckSolid(rail);
            var top = structure.GetBars(line)[1];
            Assert.That(top.Line.Length, Is.EqualTo(10f).Within(1e-4f));
            CheckNear(top.Line.Points[top.Line.Points.Count - 1].Position, new Vector3(4f, 3f, 6f));
            CheckNear(GetBounds(top.Element).Max, new Vector3(4.05f, 3.05f, 6.05f));
        }

        // Textures --------------------
        [Test]
        public void TheTextureOfABarGoesAlongItsLine()
        {
            using var line = CreateLine(Vector3.Zero, new Vector3(3f, 0f, 0f), new Vector3(3f, 0f, 4f));
            line.AddPoints(1f);
            using var structure = new Structure(new Model(), new BeamRule(Section.Rectangle(0.2f, 0.4f)), line);
            var shape = structure.Blueprint.Shapes.Single();
            (shape.StartReach, shape.EndReach) = (0.5f, 0.25f);

            var sides = GetFaces(shape.Element).Where(face => !IsEnd(face)).ToArray();
            Assert.That(sides.Length, Is.EqualTo(3 * 4 * 2));
            var distances = sides.SelectMany(face => face.UVs.Select(uv => uv.Y)).Distinct().OrderBy(v => v);
            Assert.That(distances, Is.EqualTo(new[] { -0.5f, 1f, 3f, 7.25f }).Within(1e-4f));
            var widths = sides.SelectMany(face => face.UVs.Select(uv => MathF.Round(uv.X, 4))).Distinct();
            Assert.That(widths, Is.EquivalentTo(new[] { 0f, 0.2f, 0.6f, 0.8f, 1.2f }));

            // Away from the corner the texture is as large as the bar.
            foreach (var face in sides.Where(face => face.UVs.All(uv => uv.Y < 2f))) CheckScale(face);
            foreach (var face in GetFaces(shape.Element).Where(IsEnd)) CheckScale(face);

            // It moves along with the bar.
            ((ActualPoint)line.Points[1]).Location = new Location(2f);
            Assert.That(GetFaces(shape.Element).SelectMany(face => face.UVs).Any(uv => MathF.Abs(uv.Y - 2f) < 1e-4f));

            static bool IsEnd(Face face) =>
                face.Vertices.All(vertex => MathF.Abs(vertex.Position.X + 0.5f) < 1e-4f)
                || face.Vertices.All(vertex => MathF.Abs(vertex.Position.Z - 4.25f) < 1e-4f);

            static void CheckScale(Face face)
            {
                var vertices = face.Vertices;
                for (int i = 0; i < 3; i++)
                {
                    var way = Vector3.Distance(vertices[i].Position, vertices[(i + 1) % 3].Position);
                    Assert.That(Vector2.Distance(face.UVs[i], face.UVs[(i + 1) % 3]), Is.EqualTo(way).Within(1e-4f));
                }
            }
        }
    }
}
