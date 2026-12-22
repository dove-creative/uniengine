using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.JunctionFixture;
using static BlackThunder.UniEngine.Tests.RoadMeshFixture;
using static BlackThunder.UniEngine.Tests.StructureFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class JunctionMeshTests
    {
        private const float W = LaneWidth;
        private const float LineWidth = 0.15f;

        // The turns with a guide in each picture.
        private static readonly Dictionary<string, string[]> _guides = new()
        {
            ["Wide"] = new[] { "WN", "ES" },
            ["Crossing"] = new[] { "WN", "ES" },
            ["Uneven"] = new[] { "WN", "ES" },
            ["ThreeWay"] = new[] { "WN" },
            ["Through"] = Array.Empty<string>(),
            ["FiveWay"] = new[] { "WA", "DW", "BC" },
            ["Zone"] = new[] { "WN", "WE", "SE" },
        };

        private static JunctionScene CreateScene(string picture, float shoulder = 1f, bool isReversed = false)
        {
            var scene = new JunctionScene(picture, picture == "FiveWay" ? 17f : 12f, shoulder, isReversed);
            foreach (var guide in _guides[picture]) scene.Junction.AddGuide(scene.Arms[guide[0]], scene.Arms[guide[1]]);

            return scene.Build();
        }

        private static Segment CreateBaseline(Vector2 from, Vector2 to) => new(new Node(from), new Node(to));

        // Pictures --------------------
        [Test]
        public void TheMeshesLieWhereThePictureHasThem(
            [Values("Wide", "Crossing", "Uneven", "ThreeWay", "Through", "FiveWay", "Zone")] string picture,
            [Values(0f, 1f)] float shoulder,
            [Values] bool isReversed)
        {
            using var scene = CreateScene(picture, shoulder, isReversed);
            scene.Check();
        }

        [Test]
        public void TheWayOfALinkJoinsBothLanes()
        {
            foreach (var picture in Pictures.Keys)
            {
                using var scene = CreateScene(picture);
                Assert.That(scene.Junction.Links, Is.Not.Empty);

                foreach (var link in scene.Junction.Links)
                {
                    var (from, to) = (GetName(link.FromArm), GetName(link.ToArm));
                    var start = scene.GetPlace(from).GetIn(link.FromArm.Inbound.ToList().IndexOf(link.From));
                    var end = scene.GetPlace(to).GetOut(link.ToArm.Outbound.ToList().IndexOf(link.To));
                    var path = scene.Lines.GetPath(link);
                    var drawn = JunctionScene.DrawCurve(
                        start, -scene.GetPlace(from).Outward, end, scene.GetPlace(to).Outward);

                    // The lanes end at the same Nodes.
                    Assert.That(path.From, Is.SameAs(scene.Roads[from].GetPath(link.From).To));
                    foreach (var hinge in path.Hinges)
                        Assert.That(drawn.Min(point => Vector2.Distance(point, hinge.Position)), Is.LessThan(0.2f));
                    Assert.That(Vector2.Distance(path.Hinges[0].Position, start), Is.LessThan(1e-3f));
                    Assert.That(Vector2.Distance(path.Hinges[path.Hinges.Count - 1].Position, end),
                        Is.LessThan(1e-3f));
                }

                char GetName(Arm arm) => scene.Arms.Single(each => each.Value == arm).Key;
            }
        }

        // Two roads of different widths go on into each other, without a stop line.
        [Test]
        public void AJunctionCanJoinTwoRoads()
        {
            var (wide, narrow) = (CreateRoad(2, 2), CreateRoad(1, 1));
            var junction = new Junction();
            junction.Through = (junction.Add(wide, RoadSide.End, 180f), junction.Add(narrow, RoadSide.End, 0f));
            using var first = new RoadLines(wide, CreateBaseline(new Vector2(-40f, 0f), new Vector2(-10f, 0f)));
            using var second = new RoadLines(narrow, CreateBaseline(new Vector2(40f, 0f), new Vector2(10f, 0f)));
            using var lines = new JunctionLines(junction, second, first);
            using var mesh = new JunctionMesh(new Model(), lines);

            // Its width goes evenly from four lanes to two.
            Assert.That(GetArea(mesh.Structure, RoadMaterial.Pavement), Is.EqualTo(20f * 3f * W).Within(0.1f));
            Assert.That(GetElements(mesh.Structure, RoadMaterial.White).Length, Is.EqualTo(2));
            // The innermost lanes of both roads are not the same one from the right, so no line between lanes goes on.
            Assert.That(GetElements(mesh.Structure).Count(), Is.EqualTo(3));
        }

        // Decoration --------------------
        [TestCase("Wide", "6,6 -6,6 -6,-6 6,-6")]
        [TestCase("Crossing", "3,6 -3,6 -3,-6 3,-6")]
        [TestCase("Uneven", "3,4.5 -3,4.5 -3,-4.5 3,-4.5")]
        // It goes down to the outer line of the road that passes there.
        [TestCase("ThreeWay", "3,6 -3,6 -3,-6 3,-6")]
        [TestCase("FiveWay", null)]
        [TestCase("Zone", "3,6 -3,6 -3,-6 3,-6")]
        public void ABoxLiesBetweenTheRoads(string picture, string corners)
        {
            using var scene = CreateScene(picture);
            using var box = new CenterBox(new Model(), scene.Lines);
            var expected = corners?.Split(' ').Select(corner => corner.Split(',').Select(float.Parse).ToArray())
                .Select(corner => new Vector2(corner[0], corner[1])).ToArray() ?? FindMeetings(scene);

            CheckBox(box, expected);
        }

        // Where the outer lines of neighboring roads meet, when they go straight on.
        private static Vector2[] FindMeetings(JunctionScene scene)
        {
            var places = scene.Arms.Keys.Select(scene.GetPlace)
                .OrderBy(place => (place.Angle % 360f + 360f) % 360f).ToArray();

            return places.Select((place, i) =>
            {
                var next = places[(i + 1) % places.Length];
                var (from, to) = (place.Get(place.Half), next.Get(-next.Half));
                var (way, one, other) = (to - from, -place.Outward, next.Outward);
                var rate = (way.X * other.Y - way.Y * other.X) / (one.X * other.Y - one.Y * other.X);
                return from + one * rate;
            }).ToArray();
        }

        private static void CheckBox(CenterBox box, Vector2[] corners)
        {
            var tiles = GetTiles(box.Structure);
            var length = 0f;

            for (int i = 0; i < corners.Length; i++)
            {
                var (from, to) = (corners[i], corners[(i + 1) % corners.Length]);
                var way = Vector2.Normalize(to - from);
                length += Vector2.Distance(from, to);

                // Also at the corners, and in the middle of a side where the line starts and ends.
                foreach (var rate in new[] { 0f, 0.1f, 0.49f, 0.5f, 0.51f, 0.9f })
                    foreach (var (side, isThere) in new[] { (0f, true), (0.05f, true), (0.4f, false), (-0.4f, false) })
                    {
                        if (rate == 0f && side != 0f) continue;
                        var point = Vector2.Lerp(from, to, rate) + new Vector2(way.Y, -way.X) * side;
                        Assert.That(tiles.Any(tile => tile.Covers(point)), Is.EqualTo(isThere), $"{point}");
                    }
            }

            Assert.That(GetArea(box.Structure, RoadMaterial.White), Is.EqualTo(length * LineWidth).Within(0.03f));
        }

        [Test]
        public void ABoxFollowsTheOuterLines()
        {
            using var scene = CreateScene("ThreeWay");
            using var box = new CenterBox(new Model(), scene.Lines);

            // The far side turns so much that it has a corner of its own, and the box is a triangle then.
            scene.Move('E', -32f, 14f);
            CheckBox(box, FindMeetings(scene));
            scene.Move('E', 0f, 12f);
            CheckBox(box, new[]
            {
                new Vector2(3f, 6f), new Vector2(-3f, 6f), new Vector2(-3f, -6f), new Vector2(3f, -6f),
            });
        }

        // An outer line that bends only a little passes, and the box goes down to the nearest places on it.
        [TestCase(-20f, true)]
        [TestCase(20f, true)]
        [TestCase(-40f, false)]
        public void ABoxEndsAtABentLineThatPasses(float angle, bool isPassing)
        {
            using var scene = CreateScene("ThreeWay");
            using var box = new CenterBox(new Model(), scene.Lines);
            scene.Move('E', angle, 16f);

            var meetings = FindMeetings(scene);
            if (!isPassing)
            {
                CheckBox(box, meetings);
                return;
            }

            // Both corners beside the north road are there as ever.
            var corners = meetings.Where(meeting => meeting.Y > 0f).OrderByDescending(meeting => meeting.X).ToArray();
            Assert.That(corners.Length, Is.EqualTo(2));
            var (west, east) = (scene.GetPlace('W'), scene.GetPlace('E'));
            var points = JunctionScene.DrawCurve(
                west.Get(west.Half), -west.Outward, east.Get(-east.Half), east.Outward);
            var line = points.Skip(1).SelectMany((to, i) =>
                Enumerable.Range(0, 50).Select(part => Vector2.Lerp(points[i], to, part / 50f))).ToArray();
            CheckBox(box, corners.Concat(corners.Reverse().Select(corner =>
                line.OrderBy(place => Vector2.Distance(place, corner)).First())).ToArray());
        }

        [Test]
        public void ThereIsNoBoxBetweenTwoRoads()
        {
            var junction = new Junction();
            var (west, east) = (CreateRoad(1, 1), CreateRoad(2, 1));
            junction.Add(west, RoadSide.End, 180f);
            junction.Add(east, RoadSide.End, 0f);
            using var first = new RoadLines(west, CreateBaseline(new Vector2(-40f, 0f), new Vector2(-10f, 0f)));
            using var second = new RoadLines(east, CreateBaseline(new Vector2(40f, 0f), new Vector2(10f, 0f)));
            using var lines = new JunctionLines(junction, first, second);
            using var box = new CenterBox(new Model(), lines);

            Assert.That(GetElements(box.Structure).SelectMany(GetFaces), Is.Empty);
        }

        // Seams --------------------
        // The pavements of the roads and of the junction have the same corners, so there is no gap between them.
        [Test]
        public void TheMeshesOfTheRoadsGoOnIntoTheJunction([Values] bool isReversed)
        {
            foreach (var picture in Pictures.Keys)
            {
                using var scene = CreateScene(picture, 1f, isReversed);
                var corners = GetVertices(GetElements(scene.Mesh.Structure, RoadMaterial.Pavement).Single())
                    .Select(vertex => vertex.Position).ToHashSet();

                foreach (var (name, lines) in scene.Roads)
                {
                    using var road = new RoadMesh(new Model(), lines);
                    var place = scene.GetPlace(name);
                    var shared = GetVertices(GetElements(road, RoadMaterial.Pavement).Single())
                        .Select(vertex => vertex.Position).Where(corners.Contains).ToArray();
                    Assert.That(shared.Length, Is.EqualTo(2));
                    Assert.That(Vector3.Distance(shared[0], shared[1]),
                        Is.EqualTo(2f * (place.Half + 1f)).Within(1e-3f));

                    // The outer lines meet, too.
                    var tiles = GetTiles(road.Structure).Concat(GetTiles(scene.Mesh.Structure)).ToArray();
                    foreach (var offset in new[] { place.Half - 0.07f, 0.07f - place.Half })
                        foreach (var outward in new[] { 0.01f, -0.01f })
                            Assert.That(tiles.Any(tile => tile.Material == RoadMaterial.White
                                && tile.Covers(place.Get(offset, outward))), $"{picture} {name}");
                }
            }
        }

        // A zone that reaches the junction is closed there.
        [Test]
        public void AZoneIsClosedAtTheEndOfItsRoad([Values] bool isReversed)
        {
            using var scene = CreateScene("Zone", 1f, isReversed);
            using var road = new RoadMesh(new Model(), scene.Roads['E']);
            var place = scene.GetPlace('E');
            var tiles = GetTiles(road.Structure);

            for (float offset = -W + 0.2f; offset < -0.1f; offset += 0.4f)
            {
                Assert.That(Find(offset, 0.07f), Does.Contain(RoadMaterial.Yellow).And.Contain(RoadMaterial.Zone));
                Assert.That(Find(offset, 0.3f), Does.Not.Contain(RoadMaterial.Yellow).And.Contain(RoadMaterial.Zone));
            }
            Assert.That(Find(W / 2f, 0.07f), Does.Not.Contain(RoadMaterial.Yellow));
            Assert.That(Find(-1.5f * W, 0.07f), Does.Not.Contain(RoadMaterial.Yellow));

            RoadMaterial[] Find(float offset, float outward) => tiles
                .Where(tile => tile.Covers(place.Get(offset, outward))).Select(tile => tile.Material).ToArray();
        }

        // Updates --------------------
        [Test]
        public void TheJunctionFollowsItsRoads()
        {
            using var scene = CreateScene("Wide");
            var model = scene.Mesh.Structure.Model;
            using var box = new CenterBox(model, scene.Lines);
            using var road = new RoadMesh(model, scene.Roads['N']);
            var elements = model.Elements.ToArray();

            scene.Move('N', 75f, 14f);
            scene.Check();
            CheckBox(box, FindMeetings(scene));
            scene.Move('N', 100f, 11f);
            scene.Move('S', 250f, 13f);
            scene.Check();
            CheckBox(box, FindMeetings(scene));
            Assert.That(model.Elements, Is.EqualTo(elements));
        }

        [Test]
        public void EveryMeshIsDrawnOnce()
        {
            using var scene = CreateScene("Wide");
            var model = scene.Mesh.Structure.Model;
            using var box = new CenterBox(model, scene.Lines);
            using var road = new RoadMesh(model, scene.Roads['N']);
            using var other = new RoadMesh(model, scene.Roads['S']);
            var reports = 0;
            model.EventHub.Connect(this).OnUpdated(() => reports++);

            // One Node moves, and the road, the junction and the box follow it. The other road has nothing to do.
            var far = (Node)((Segment)scene.Roads['N'].Baseline).From;
            far.Position += new Vector2(3f, 0f);
            Assert.That(reports, Is.EqualTo(3));
        }

        // A road can reach further in than its neighbors on both sides, and it still lies between them.
        [Test]
        public void NeighborsAreFoundByTheirDirections()
        {
            JunctionScene.Place Create(char name, float angle, float distance) => new()
            {
                Name = name, Angle = angle, Distance = distance, In = 1, Out = 1, Shoulder = 1f,
            };

            using var scene = new JunctionScene(new[]
            {
                Create('A', 0f, 30f), Create('B', 50f, 11f), Create('C', 100f, 30f),
            });
            scene.Build().Check();
        }

        // While a road is too long for its baseline, the junction has no place to end there.
        [Test]
        public void ThePavementWaitsForItsRoads()
        {
            using var scene = CreateScene("Crossing");
            var end = (Node)((Segment)scene.Roads['N'].Baseline).To;
            var place = end.Position;

            end.Position += new Vector2(0f, 5f);
            Assert.That(GetElements(scene.Mesh.Structure, RoadMaterial.Pavement), Is.Empty);
            end.Position = place;
            scene.Check();
        }

        // Lifetime --------------------
        [TestCase("Mesh"), TestCase("Structure"), TestCase("Model")]
        [TestCase("Lines"), TestCase("Road"), TestCase("Baseline")]
        public void AMeshEndsWithWhatItIsMadeOf(string end)
        {
            var scene = CreateScene("ThreeWay");
            var model = scene.Mesh.Structure.Model;
            var box = new CenterBox(model, scene.Lines);
            var baselines = scene.Roads.Values.Select(lines => (Segment)lines.Baseline).ToArray();

            if (end == "Mesh") scene.Mesh.Dispose();
            else if (end == "Structure") scene.Mesh.Structure.Dispose();
            else if (end == "Model") model.Dispose();
            else if (end == "Lines") scene.Lines.Dispose();
            else if (end == "Road") scene.Roads['N'].Dispose();
            else baselines[0].Dispose();

            Assert.That((scene.Mesh.IsDisposed, scene.Mesh.Structure.IsDisposed), Is.EqualTo((true, true)));
            Assert.That(scene.Lines.IsDisposed, Is.EqualTo(end is "Lines" or "Road" or "Baseline"));
            Assert.That(box.IsDisposed, Is.EqualTo(end is not ("Mesh" or "Structure")));
            if (end != "Model") Assert.That(model.Elements.Count, Is.EqualTo(box.IsDisposed ? 0 : 1));

            // The other roads stay until they end themselves, and then nothing listens to their baselines.
            var ended = end == "Road" ? 'N' : end == "Baseline" ? 'W' : ' ';
            foreach (var (name, lines) in scene.Roads) Assert.That(lines.IsDisposed, Is.EqualTo(name == ended));
            scene.Dispose();
            Assert.That((scene.Lines.IsDisposed, box.IsDisposed), Is.EqualTo((true, true)));
            foreach (var baseline in baselines.Where(baseline => !baseline.IsDisposed))
                Assert.That(((EventHub<int>)baseline.EventHub).ConnectionCount, Is.Zero);
        }

        [Test]
        public void TheLinesOfEveryRoadAreNeeded()
        {
            using var scene = CreateScene("ThreeWay");
            using var other = CreateScene("ThreeWay");
            var (junction, roads) = (scene.Junction, scene.Roads.Values.ToArray());

            foreach (var wrong in new[]
            {
                roads.Take(2), roads.Append(roads[0]), roads.Append(other.Roads['N']), roads.Append(null),
            })
                Assert.Throws<ArgumentException>(() => new JunctionLines(junction, wrong.ToArray()));
            Assert.Throws<ArgumentNullException>(() => new JunctionLines(junction, null));
            Assert.Throws<ArgumentNullException>(() => new JunctionLines(null, roads));
            Assert.Throws<ArgumentNullException>(() => new JunctionMesh(null, scene.Lines));
            Assert.Throws<ArgumentNullException>(() => new JunctionMesh(new Model(), null));
            Assert.Throws<ArgumentNullException>(() => new CenterBox(null, scene.Lines));
            Assert.Throws<ArgumentNullException>(() => new CenterBox(new Model(), null));

            var single = new Junction();
            single.Add(roads[0].Road, RoadSide.End, 0f);
            Assert.Throws<ArgumentException>(() => new JunctionLines(single, roads[0]));
        }

        [Test]
        public void EditsNeedOtherLines()
        {
            using var scene = CreateScene("ThreeWay");
            var (junction, roads) = (scene.Junction, scene.Roads.Values.ToArray());

            var link = junction.Links[0];
            junction.Disconnect(link);
            Assert.That(scene.Lines.GetPath(junction.Connect(link.From, link.To)), Is.Null);
            Assert.Throws<ArgumentNullException>(() => scene.Lines.GetPath(null));

            // The lanes of the road are not those of its lines any more. What was made before stays as it is.
            roads[0].Road.Drop(3, 10f, 2f);
            Assert.Throws<InvalidOperationException>(() => new JunctionLines(junction, roads));
            scene.Check();

            scene.Lines.Dispose();
            Assert.Throws<ArgumentException>(() => new JunctionMesh(new Model(), scene.Lines));
            Assert.Throws<ArgumentException>(() => new CenterBox(new Model(), scene.Lines));
            roads[1].Dispose();
            Assert.Throws<ArgumentException>(() => new RoadMesh(new Model(), roads[1]));
            Assert.Throws<ArgumentException>(() => new JunctionLines(junction, roads));
        }
    }
}
