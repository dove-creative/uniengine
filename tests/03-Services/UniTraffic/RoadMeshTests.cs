using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.RoadMeshFixture;
using static BlackThunder.UniEngine.Tests.StructureFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class RoadMeshTests
    {
        private const float Length = 60f;
        private const float W = 3f;
        private const LaneDirection F = LaneDirection.Forward;
        private const LaneDirection B = LaneDirection.Backward;

        // Fixture --------------------
        // ← ← ‖ → →, with one edit for each of the pictures that the lane table was drawn with.
        private static Road CreateRoad(string edit, Cap cap = Cap.Smooth)
        {
            var road = new Road(Length, W, new Pivot(2), B, B, F, F);
            if (edit == "Cover") road.Cover(2, 15f, 45f, 8f, cap, cap);
            else if (edit == "CoverOuter") road.Cover(3, 15f, 45f, 8f, cap, cap);
            else if (edit == "Insert") road.Insert(2, 15f, 45f, 8f, cap, cap);
            else if (edit == "InsertLeft") road.Insert(1, 15f, 45f, 8f, cap, cap);
            else if (edit == "DropOuter") road.Drop(3, 25f, 8f, cap);
            else if (edit == "DropInner") road.Drop(2, 25f, 8f, cap);

            return road;
        }

        private static Segment CreateBaseline(float length = Length) =>
            new(new Node(), new Node(new Vector2(length, 0f)));

        private static IEnumerable<float> GetDistances(float gap = 0.73f)
        {
            for (float distance = gap / 2f; distance < Length; distance += gap) yield return distance;
        }

        // For a baseline that goes straight into a direction.
        private static Func<float, float, Vector2> GetPlaces(Vector2 from, Vector2 direction) => (distance, side) =>
            from + direction * distance + new Vector2(direction.Y, -direction.X) * side;

        private static int GetConnectionCount(Segment segment) =>
            ((EventHub<int>)segment.EventHub).ConnectionCount;

        // Tables --------------------
        [Test]
        public void TheMeshesLieWhereTheTableSays(
            [Values("None", "Cover", "CoverOuter", "Insert", "InsertLeft", "DropOuter", "DropInner")] string edit,
            [Values] Cap cap)
        {
            var baseline = CreateBaseline();
            using var mesh = new RoadMesh(new Model(), CreateRoad(edit, cap), baseline);

            CheckLikeTable(mesh, GetPlaces(Vector2.Zero, Vector2.UnitX), GetDistances());
            CheckSeenFromAbove(mesh);
        }

        // The area under a diagonal is half of its cell in either shape.
        [TestCase("None", 4f * W * Length, 0f)]
        [TestCase("Cover", 4f * W * Length, W * 22f)]
        [TestCase("CoverOuter", 4f * W * Length, W * 22f)]
        [TestCase("Insert", 4f * W * Length + W * 22f, W * 22f)]
        [TestCase("InsertLeft", 4f * W * Length + W * 22f, W * 22f)]
        [TestCase("DropOuter", 4f * W * Length - W * 31f, 0f)]
        [TestCase("DropInner", 4f * W * Length - W * 31f, 0f)]
        public void ThePavementAndZonesHaveTheAreaOfTheirPieces(string edit, float pavement, float zone)
        {
            using var mesh = new RoadMesh(new Model(), CreateRoad(edit), CreateBaseline());

            Assert.That(GetArea(mesh, RoadMaterial.Pavement), Is.EqualTo(pavement).Within(0.01f));
            Assert.That(GetArea(mesh, RoadMaterial.Zone), Is.EqualTo(zone).Within(0.01f));
            Assert.That(GetElements(mesh, RoadMaterial.Pavement).Length, Is.EqualTo(1));
            Assert.That(GetElements(mesh, RoadMaterial.Zone).Length, Is.EqualTo(zone > 0f ? 1 : 0));
        }

        [Test]
        public void LinesThatGoOnAreOneMesh()
        {
            // Without an edit each border is a line. The inserted zone has a yellow line around it, which goes on along
            // the center line on one side, and the lanes beside it keep one dashed line all the way.
            CheckCounts("None", 2, 2, 1);
            CheckCounts("Insert", 2, 2, 2);
            // The dashed line beside the covered lane stops along the zone, and a solid one takes its place.
            CheckCounts("Cover", 2, 3, 2);
            // The outer zone has its own line on the inside only.
            CheckCounts("CoverOuter", 2, 3, 2);
            CheckCounts("DropInner", 2, 2, 1);

            // Where lines meet, the one along the rows goes on straight.
            using var inserted = new RoadMesh(new Model(), CreateRoad("Insert"), CreateBaseline());
            var bounds = GetElements(inserted, RoadMaterial.Yellow)
                .Select(GetBounds).OrderBy(each => each.Min.X).ToArray();
            Assert.That(bounds.Select(each => (each.Min.X, each.Max.X - each.Min.X > 59f, each.Min.Z > -0.1f)),
                Is.EqualTo(new[] { (0f, true, true), (bounds[1].Min.X, false, false) }));

            static void CheckCounts(string edit, params int[] counts)
            {
                using var mesh = new RoadMesh(new Model(), CreateRoad(edit), CreateBaseline());
                var materials = new[] { RoadMaterial.White, RoadMaterial.WhiteDashed, RoadMaterial.Yellow };
                Assert.That(materials.Select(material => GetElements(mesh, material).Length), Is.EqualTo(counts), edit);
            }
        }

        [Test]
        public void EachMaterialLiesAboveTheOnesBelow()
        {
            using var mesh = new RoadMesh(new Model(), CreateRoad("Cover"), CreateBaseline());

            // Guides are only in junctions.
            var materials = Enum.GetValues(typeof(RoadMaterial)).Cast<RoadMaterial>()
                .Except(new[] { RoadMaterial.WhiteGuide });
            var heights = materials.Select(material =>
                GetElements(mesh, material).SelectMany(GetVertices)
                    .Select(vertex => MathF.Round(vertex.Position.Y, 5)).Distinct().Single());
            Assert.That(heights, Is.EqualTo(new[] { 0f, 0.005f, 0.01f, 0.01f, 0.012f }).Within(1e-5f));
        }

        [Test]
        public void TheTextureGoesAlongTheRoad()
        {
            using var mesh = new RoadMesh(new Model(), CreateRoad("Insert"), CreateBaseline());

            // Pavement and zones have the same places as the table.
            foreach (var material in new[] { RoadMaterial.Pavement, RoadMaterial.Zone })
                foreach (var face in GetElements(mesh, material).SelectMany(GetFaces))
                    foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                        Assert.That(Vector2.Distance(uv, new Vector2(-vertex.Position.Z, vertex.Position.X)),
                            Is.LessThan(1e-3f));

            // The outer line on the left is straight, so it has the distance, too.
            var line = GetElements(mesh, RoadMaterial.White)
                .Single(element => GetVertices(element).All(vertex => vertex.Position.Z > 0f));
            foreach (var (vertex, uv) in GetFaces(line).SelectMany(face => face.Vertices.Zip(face.UVs)))
            {
                Assert.That(uv.Y, Is.EqualTo(vertex.Position.X).Within(1e-3f));
                Assert.That(uv.X, Is.EqualTo(0f).Within(1e-4f).Or.EqualTo(0.15f).Within(1e-4f));
            }
        }

        [Test]
        public void AFinishedRoadEndsInATip()
        {
            var road = new Road(Length, W, new Pivot(0), F);
            road.Drop(0, 20f, 8f);
            using var mesh = new RoadMesh(new Model(), road, CreateBaseline());

            Assert.That(GetArea(mesh, RoadMaterial.Pavement), Is.EqualTo(W * 24f).Within(0.01f));
            Assert.That(
                GetBounds(GetElements(mesh, RoadMaterial.Pavement).Single()).Max.X, Is.EqualTo(28f).Within(0.01f));
        }

        // Baselines --------------------
        [TestCase("Cover")]
        [TestCase("Insert")]
        [TestCase("DropInner")]
        public void ARoadFollowsABaselineWithATurn(string edit)
        {
            foreach (var angle in new[] { -0.9f, 0.6f })
            {
                // The turn lies behind the transitions, or between two of them.
                var start = edit == "DropInner" ? 42f : 30f;
                var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var corner = new Vector2(start, 0f);
                var nodes = new[] { new Node(), new Node(corner), new Node(corner + direction * (Length - start)) };
                using var route = new Route();
                route.Append(new SegmentView(new Segment(nodes[0], nodes[1]), true));
                route.Append(new SegmentView(new Segment(nodes[1], nodes[2]), true));
                using var mesh = new RoadMesh(new Model(), CreateRoad(edit), route);

                // Near the turn a place lies at another distance on either side.
                var first = GetPlaces(Vector2.Zero, Vector2.UnitX);
                var second = GetPlaces(corner - direction * start, direction);
                CheckLikeTable(mesh, (distance, side) => (distance < start ? first : second)(distance, side),
                    GetDistances().Where(distance => MathF.Abs(distance - start) > 9f));
                CheckSeenFromAbove(mesh);
            }
        }

        [Test]
        public void ARoadFollowsACurve()
        {
            var baseline = new Segment(
                new Node(), new Node(new Vector2(40f, 40f)), new QuadraticBezierShaper().CreateEntry());
            baseline.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.5f;
            baseline.ShaperEntry.Handles.Add(new ControlHandle(new Vector2(40f, 0f)));
            var road = new Road(baseline.Length, W, new Pivot(2), B, B, F, F);
            road.Insert(2, 15f, 45f, 8f);
            using var mesh = new RoadMesh(new Model(), road, baseline);

            CheckLikeTable(mesh, (distance, side) =>
            {
                Assert.That(baseline.TryGetTransform(new Location(distance), out Transform2D place));
                var (sine, cosine) = MathF.SinCos(place.Rotation * MathF.PI / 180f);
                var direction = new Vector2(cosine, sine);
                return GetPlaces(place.Position, direction)(0f, side);
            }, GetDistances());
            CheckSeenFromAbove(mesh);
        }

        [Test]
        public void TheMeshesFollowTheBaselineAtOnce()
        {
            var baseline = CreateBaseline();
            using var mesh = new RoadMesh(new Model(), CreateRoad("Insert"), baseline);
            var elements = GetElements(mesh).ToArray();
            var reports = 0;
            mesh.Structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            // However many lines a road has, the meshes are drawn once.
            var direction = new Vector2(0.6f, 0.8f);
            ((Node)baseline.To).Position = direction * Length;
            Assert.That(reports, Is.EqualTo(1));
            Assert.That(GetElements(mesh), Is.EqualTo(elements));
            CheckLikeTable(mesh, GetPlaces(Vector2.Zero, direction), GetDistances());

            // It looks like a road that is made there.
            using var other = new RoadMesh(new Model(), mesh.Road, baseline);
            foreach (var (element, expected) in GetElements(mesh).Zip(GetElements(other)))
                foreach (var (vertex, place) in GetVertices(element).Zip(GetVertices(expected)))
                    CheckNear(vertex.Position, place.Position, 1e-3f);

            using (mesh.Structure.Edit())
            {
                ((Node)baseline.From).Position = new Vector2(1f, 2f);
                ((Node)baseline.To).Position = new Vector2(1f, 2f) + direction * Length;
            }
            Assert.That(reports, Is.EqualTo(2));
            CheckLikeTable(mesh, GetPlaces(new Vector2(1f, 2f), direction), GetDistances());
        }

        [Test]
        public void AShorterBaselineHidesWhatDoesNotFit()
        {
            var baseline = CreateBaseline();
            var road = CreateRoad("Cover");
            using var mesh = new RoadMesh(new Model(), road, baseline);

            // The areas are gone, and of the lines only those are left that do not go on to the end of the road.
            ((Node)baseline.To).Position = new Vector2(50f, 0f);
            Assert.That(GetElements(mesh, RoadMaterial.Pavement), Is.Empty);
            Assert.That(GetElements(mesh, RoadMaterial.Zone), Is.Empty);
            Assert.That(GetElements(mesh, RoadMaterial.White), Is.Empty);
            Assert.That(GetElements(mesh, RoadMaterial.WhiteDashed).Length, Is.EqualTo(1));
            Assert.That(GetElements(mesh, RoadMaterial.Yellow).Length, Is.EqualTo(1));

            ((Node)baseline.To).Position = Vector2.Zero;
            Assert.That(GetElements(mesh).SelectMany(GetFaces), Is.Empty);

            // A longer one has the road at its start.
            ((Node)baseline.To).Position = new Vector2(0f, 70f);
            CheckLikeTable(mesh, GetPlaces(Vector2.Zero, Vector2.UnitY), GetDistances());
            ((Node)baseline.To).Position = new Vector2(Length, 0f);
            CheckLikeTable(mesh, GetPlaces(Vector2.Zero, Vector2.UnitX), GetDistances());
        }

        // Lifetime --------------------
        [Test]
        public void ARoadMeshEndsWithItsBaselineOrModel()
        {
            foreach (var end in new[] { "Mesh", "Structure", "Baseline", "Model" })
            {
                var (model, baseline) = (new Model(), CreateBaseline());
                var bar = model.CreateElement();
                var mesh = new RoadMesh(model, CreateRoad("Insert"), baseline);
                var connections = GetConnectionCount(baseline);
                Assert.That(model.Elements.Count, Is.GreaterThan(1));

                if (end == "Mesh") mesh.Dispose();
                else if (end == "Structure") mesh.Structure.Dispose();
                else if (end == "Baseline") baseline.Dispose();
                else model.Dispose();

                Assert.That((mesh.IsDisposed, mesh.Structure.IsDisposed), Is.EqualTo((true, true)), end);
                if (end != "Model") Assert.That(model.Elements, Is.EqualTo(new[] { bar }), end);
                if (end != "Baseline")
                {
                    Assert.That((baseline.IsDisposed, GetConnectionCount(baseline) < connections),
                        Is.EqualTo((false, true)), end);
                    Assert.DoesNotThrow(() => ((Node)baseline.To).Position = Vector2.UnitY);
                }

                Assert.DoesNotThrow(mesh.Dispose);
            }
        }

        [Test]
        public void ARoadMeshNeedsABaselineThatFits()
        {
            var (model, road) = (new Model(), CreateRoad("None"));
            Assert.Throws<ArgumentException>(() => new RoadMesh(model, road, CreateBaseline(59.9f)));
            Assert.Throws<ArgumentException>(() => new RoadMesh(model, road, CreateBaseline(60.1f)));
            Assert.Throws<ArgumentNullException>(() => new RoadMesh(null, road, CreateBaseline()));
            Assert.Throws<ArgumentNullException>(() => new RoadMesh(model, null, CreateBaseline()));
            Assert.Throws<ArgumentNullException>(() => new RoadMesh(model, road, null));

            var ended = CreateBaseline();
            ended.Dispose();
            Assert.Throws<ArgumentException>(() => new RoadMesh(model, road, ended));
            Assert.That(model.Elements, Is.Empty);

            var ends = new Model();
            ends.Dispose();
            Assert.Throws<ObjectDisposedException>(() => new RoadMesh(ends, road, CreateBaseline()));
        }

        [Test]
        public void CutsCanLieAlmostAtTheSamePlace()
        {
            // The transitions of two rows start and end nearer to each other than any segment can be long.
            var road = CreateRoad("None");
            road.Cover(2, 15f, 45f, 8f);
            road.Cover(1, 15.0002f, 45.0002f, 8f);
            using var mesh = new RoadMesh(new Model(), road, CreateBaseline());
            CheckLikeTable(mesh, GetPlaces(Vector2.Zero, Vector2.UnitX), GetDistances());

            var sharp = CreateRoad("None");
            sharp.Cover(2, 15f, 45f, 0.0005f);
            Assert.Throws<ArgumentException>(() => new RoadMesh(new Model(), sharp, CreateBaseline()));
        }
    }
}
