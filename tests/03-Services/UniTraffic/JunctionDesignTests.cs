using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.JunctionFixture;
using static BlackThunder.UniEngine.Tests.TrafficFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class JunctionDesignTests
    {
        // The lanes with a guide in each picture.
        private static readonly Dictionary<string, string[]> _guides = new()
        {
            ["Wide"] = new[] { "W1N1", "E1S1" },
            ["Crossing"] = new[] { "W1N0", "E1S0" },
            ["Uneven"] = new[] { "W1N0", "E1S0" },
            ["ThreeWay"] = new[] { "W1N0" },
            ["Through"] = Array.Empty<string>(),
            ["FiveWay"] = new[] { "W0A0", "D1W0", "B2C1" },
            ["Zone"] = new[] { "W1N0", "W0E0", "S0E0" },
        };

        private static JunctionScene CreateScene(string picture, float shoulder = 1f, bool isReversed = false)
        {
            var scene = new JunctionScene(picture, picture == "FiveWay" ? 17f : 12f, shoulder, isReversed);
            var names = Describe(scene.Junction, scene.Ends).ToList();
            foreach (var guide in _guides[picture]) scene.Junction.AddGuide(scene.Junction.Lanes[names.IndexOf(guide)]);
            scene.Designs.Update();

            return scene;
        }

        // Pictures --------------------
        [Test]
        public void TheDesignLiesWhereThePictureHasIt(
            [Values("Wide", "Crossing", "Uneven", "ThreeWay", "Through", "FiveWay", "Zone")] string picture,
            [Values(0f, 1f)] float shoulder,
            [Values] bool isReversed) => CreateScene(picture, shoulder, isReversed).Check();

        [Test]
        public void ALaneGoesFromRoadToRoad()
        {
            foreach (var picture in Pictures.Keys)
            {
                var scene = CreateScene(picture);

                foreach (var lane in scene.Junction.Lanes)
                {
                    var (from, start, to, end) = Read(lane, scene.Ends);
                    var (one, other) = (scene.GetPlace(from), scene.GetPlace(to));
                    var drawn = JunctionScene.DrawCurve(
                        one.GetIn(start), -one.Outward, other.GetOut(end), other.Outward);

                    foreach (var hinge in lane.Path.Hinges)
                        Assert.That(drawn.Min(point => Vector2.Distance(point, hinge.Position)), Is.LessThan(0.2f));
                    CheckNear(lane.Path.Hinges[0].Position, one.GetIn(start));
                    CheckNear(lane.Path.Hinges[^1].Position, other.GetOut(end));
                }
            }
        }

        // Two lanes each way go through. The center line belongs to both directions.
        [Test]
        public void EachLineGoesThroughOnce() => Assert.That(CreateScene("Through").Design.Lines
            .Select(line => line.Material).Where(line => line is RoadMaterial.Yellow or RoadMaterial.WhiteDashed),
            Is.EquivalentTo(new[] { RoadMaterial.Yellow, RoadMaterial.WhiteDashed, RoadMaterial.WhiteDashed }));

        // Nobody has to stop where a road only branches off another one.
        [Test]
        public void ABranchMakesNoCrossing()
        {
            var scene = CreateScene("ThreeWay");
            Assert.That(CountStops(), Is.EqualTo(3));
            scene.Junction.Branches = new[] { scene.Ends['N'] };
            scene.Designs.Update();
            Assert.That(CountStops(), Is.EqualTo(0));
            Assert.Throws<ArgumentNullException>(() => scene.Junction.Branches = null);

            int CountStops() => scene.Design.Lines.Count(line => line.Width > 0.5f);
        }

        // Two roads of different widths go on into each other, without a stop line.
        [Test]
        public void AJunctionCanJoinTwoRoads()
        {
            var scene = new JunctionScene(new[]
            {
                new Place { Name = 'W', Angle = 180f, Distance = 10f, In = 2, Out = 2 },
                new Place { Name = 'E', Angle = 0f, Distance = 10f, In = 1, Out = 1 },
            }, ('W', 'E'));

            // Its width goes evenly from four lanes to two, and it lies on both roads a little.
            Assert.That(scene.Design.GetTiles().GetArea(RoadMaterial.Pavement),
                Is.EqualTo(20f * 3f * W + 0.05f * (4f + 2f) * W).Within(0.1f));
            // Only the center line goes on, because the innermost lanes are not the same ones from the right.
            Assert.That(scene.Design.Lines.Select(line => line.Material),
                Is.EqualTo(new[] { RoadMaterial.White, RoadMaterial.White, RoadMaterial.Yellow }));
            scene.Check();
        }

        // From a wide shoulder to a road without one the edge comes nearer than the outer line, which still lies on
        // pavement with its whole width.
        [Test]
        public void ShouldersCanHaveDifferentWidths() => new JunctionScene(new[]
        {
            new Place { Name = 'A', Angle = -80f, Distance = 10.3f, In = 3, Out = 2, Shoulder = 1.5f },
            new Place { Name = 'B', Angle = 163f, Distance = 15.4f, In = 2, Out = 3, Shoulder = 0.75f },
            new Place { Name = 'D', Angle = 81f, Distance = 15.6f, In = 1, Out = 1 },
        }).Check();

        // Roads that come too near to each other before the junction lie on each other. No outer line goes through
        // another road, and the pavement is there everywhere.
        [Test]
        public void RoadsCanLieOnEachOther()
        {
            var scene = new JunctionScene(new[]
            {
                new Place { Name = 'A', Angle = 0f, Distance = 8f, In = 2, Out = 2, Shoulder = 0.5f },
                new Place { Name = 'B', Angle = 40f, Distance = 8f, In = 2, Out = 2, Shoulder = 0.5f },
                new Place { Name = 'C', Angle = 200f, Distance = 8f, In = 2, Out = 2, Shoulder = 0.5f },
            });
            CheckWithoutGaps(scene.Designs);
            var tiles = scene.Designs.GetTiles();
            CheckSeenFromAbove(tiles);
            var designs = scene.Designs.Designs;
            // Stop lines are white as well.
            var ends = scene.Ends.Keys.Select(scene.GetPlace).ToArray();
            var (hidden, painted) = (0, 0);

            foreach (var design in designs)
                foreach (var line in design.Lines
                    .Where(line => line.Material == RoadMaterial.White && line.Width == LineWidth))
                {
                    var length = line.Path.Segment.Length;
                    for (float distance = 0.1f; distance < length - 0.1f; distance += 0.1f)
                    {
                        var points = line.Path.GetPoints(distance, distance + 0.05f).ToArray();
                        var place = points[0].Position;
                        var right = GetRight(points[^1].Position - place);
                        var answers = new[] { 0.3f, 0f, -0.3f }.Select(side => designs.Any(other =>
                            other != design && other.Areas.Any(area => area.Contains(place + right * side))))
                            .Distinct().ToArray();
                        if (answers.Length > 1 || ends.Any(end =>
                            MathF.Abs(Vector2.Dot(place - end.Get(0f), end.Outward)) < 1f)) continue;

                        var found = tiles.Look(place + right * line.Middle);
                        Assert.That(found, Does.Contain(RoadMaterial.Pavement));
                        Assert.That(found.Contains(RoadMaterial.White), Is.EqualTo(!answers[0]), $"{place}");
                        if (answers[0]) hidden++;
                        else painted++;
                    }
                }

            Assert.That((hidden > 20, painted > 400), Is.EqualTo((true, true)), $"{hidden}, {painted}");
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
            var scene = CreateScene(picture);
            var expected = corners?.Split(' ').Select(corner => corner.Split(',').Select(float.Parse).ToArray())
                .Select(corner => new Vector2(corner[0], corner[1])).ToArray() ?? FindMeetings(scene);

            CheckBox(scene, expected);
        }

        // Where the outer lines of neighboring roads meet, when they go straight on.
        private static Vector2[] FindMeetings(JunctionScene scene)
        {
            var places = scene.Ends.Keys.Select(scene.GetPlace)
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

        // Without one the lines are the same but for the box.
        private static DesignLine FindBox(JunctionScene scene)
        {
            scene.Junction.HasBox = false;
            scene.Designs.Update();
            var count = scene.Design.Lines.Count;
            scene.Junction.HasBox = true;
            scene.Designs.Update();
            Assert.That(scene.Design.Lines.Count - count, Is.LessThanOrEqualTo(1));
            return scene.Design.Lines.Count > count ? scene.Design.Lines[^1] : null;
        }

        private static void CheckBox(JunctionScene scene, Vector2[] corners)
        {
            var box = FindBox(scene);
            Assert.That(box.Material, Is.EqualTo(RoadMaterial.White));
            var tiles = Tile.Create(RoadFace.Create(box, 0f, box.Path.Segment.Length)).ToArray();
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

            Assert.That(tiles.GetArea(RoadMaterial.White), Is.EqualTo(length * LineWidth).Within(0.03f));
        }

        [Test]
        public void ABoxFollowsTheOuterLines()
        {
            var scene = CreateScene("ThreeWay");

            // The far side turns so much that it has a corner of its own, and the box is a triangle then.
            scene.Move('E', -32f, 14f);
            CheckBox(scene, FindMeetings(scene));
            scene.Move('E', 0f, 12f);
            CheckBox(scene, new[]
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
            var scene = CreateScene("ThreeWay");
            scene.Move('E', angle, 16f);

            var meetings = FindMeetings(scene);
            if (!isPassing)
            {
                CheckBox(scene, meetings);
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
            CheckBox(scene, corners.Concat(corners.Reverse().Select(corner =>
                line.OrderBy(place => Vector2.Distance(place, corner)).First())).ToArray());
        }

        [Test]
        public void ThereIsNoBoxBetweenTwoRoads() => Assert.That(FindBox(new JunctionScene(new[]
        {
            new Place { Name = 'W', Angle = 180f, Distance = 10f, In = 1, Out = 1 },
            new Place { Name = 'E', Angle = 0f, Distance = 10f, In = 1, Out = 2 },
        })), Is.Null);

        // Seams --------------------
        // The pavements of the roads and of the junction lie on each other a little, so there is no gap between them.
        [Test]
        public void TheRoadsGoOnIntoTheJunction([Values] bool isReversed)
        {
            foreach (var picture in Pictures.Keys)
            {
                var scene = CreateScene(picture, 1f, isReversed);
                CheckWithoutGaps(scene.Designs);
                var tiles = scene.Designs.GetTiles();
                CheckSeenFromAbove(tiles);

                foreach (var place in scene.Ends.Keys.Select(scene.GetPlace))
                {
                    foreach (var outward in new[] { -0.07f, -0.05f, -0.01f, -0.001f, 0f, 0.001f, 0.01f, 0.05f, 0.07f })
                        for (float offset = -place.Half - 0.95f; offset < place.Half + 1f; offset += 0.1f)
                            Assert.That(tiles.Look(place.Get(offset, outward)),
                                Does.Contain(RoadMaterial.Pavement), $"{picture} {place.Name} {offset}");

                    // The outer lines meet, too.
                    foreach (var offset in new[] { place.Half - 0.07f, 0.07f - place.Half })
                        foreach (var outward in new[] { 0.01f, -0.01f })
                            Assert.That(tiles.Look(place.Get(offset, outward)),
                                Does.Contain(RoadMaterial.White), $"{picture} {place.Name}");
                }
            }
        }

        // Updates --------------------
        [Test]
        public void TheJunctionFollowsItsRoads()
        {
            var scene = CreateScene("Wide");
            var road = scene.Designs.GetDesign(scene.Ends['S'].Avenue);

            scene.Move('N', 75f, 14f);
            scene.Check();
            Assert.That(scene.Designs.GetDesign(scene.Ends['S'].Avenue), Is.SameAs(road));
            scene.Move('N', 100f, 11f);
            scene.Move('S', 250f, 13f);
            scene.Check();
            CheckBox(scene, FindMeetings(scene));

            // The same Design stays until something has changed.
            var design = scene.Design;
            scene.Designs.Update();
            Assert.That(scene.Design, Is.SameAs(design));
        }

        [Test]
        public void TheDesignShowsWhichLanesAreThere()
        {
            var scene = CreateScene("Crossing");
            foreach (var guide in scene.Junction.Guides.ToArray()) scene.Junction.RemoveGuide(guide);
            scene.Designs.Update();
            Assert.That(scene.Design.Lines.Any(line => line.Material == RoadMaterial.WhiteGuide), Is.False);
            scene.Check();

            // A road without any lane to the junction does not belong to it any more.
            var north = scene.Ends['N'];
            var design = scene.Design;
            foreach (var lane in scene.Junction.Lanes.Where(lane =>
                lane.Start == north.Inbound[0].End || lane.End == north.Outbound[0].Start).ToArray())
                scene.Junction.RemoveLane(lane);
            scene.Designs.Update();
            Assert.That(design.Max.Y - scene.Design.Max.Y, Is.GreaterThan(4f));
        }

        // A road can reach further in than its neighbors on both sides, and it still lies between them.
        [Test]
        public void NeighborsAreFoundByTheirDirections()
        {
            static Place Create(char name, float angle, float distance) => new()
            {
                Name = name, Angle = angle, Distance = distance, In = 1, Out = 1, Shoulder = 1f,
            };

            new JunctionScene(new[] { Create('A', 0f, 30f), Create('B', 50f, 11f), Create('C', 100f, 30f) }).Check();
        }

        // While the line of a road is too short for it, the junction does without.
        [Test]
        public void TheJunctionWaitsForItsRoads()
        {
            var scene = CreateScene("Crossing");
            var road = scene.Ends['N'].Avenue;
            road.Split(road.Lanes[0], RoadLength - 1f);
            scene.Designs.Update();
            scene.Check();

            var far = (Node)((Segment)road.Spine.Line).From;
            var place = far.Position;
            far.Position -= new Vector2(0f, 5f);
            scene.Designs.Update();
            Assert.That((road.Spine.IsFit, scene.Designs.GetDesign(road)), Is.EqualTo((false, (Design)null)));
            Assert.That(scene.Design, Is.Not.Null);
            far.Position = place;
            scene.Designs.Update();
            scene.Check();
        }

        // Branches --------------------
        // A lane leaves the road just before the junction and comes to it on its own. What lies between both belongs
        // to the pavement up to there.
        [Test]
        public void ABranchOfARoadLiesBesideIt()
        {
            var places = GetPlaces("Crossing", 14f, 0.5f).ToArray();
            var roads = places.ToDictionary(place => place.Name, CreateRoad);
            var west = roads['W'];
            var outer = west.Lanes[0];
            west.RemoveLane(west.Split(outer, RoadLength - 10f));
            var branch = new Avenue(CreateLine(new Vector2(-17f, -5.6f), new Vector2(-14f, -6.3f)), W, F) { Shoulder = 0.5f };
            west.Open(SpineSide.End, outer);
            var exit = new Junction();
            exit.AddLane(outer, branch.Lanes[0]);

            var junction = new Junction { HasBox = true };
            junction.ConnectLanes(places.Select(place => GetEnd(place, roads[place.Name]))
                .Append(branch.GetEnd(SpineSide.End)).ToArray());
            var designs = new DesignManager();
            foreach (var avenue in roads.Values.Append(branch)) designs.Add(avenue);
            designs.Add(junction);
            designs.Add(exit);
            designs.Update();
            CheckWithoutGaps(designs);
            var tiles = designs.GetTiles();
            CheckSeenFromAbove(tiles);

            // All the way across at the junction, on both sides of its border.
            foreach (var x in new[] { -14.1f, -14.01f, -13.99f, -13.9f, -13f })
                for (float y = -7.9f; y < 6f; y += 0.13f)
                    Assert.That(tiles.Look(new Vector2(x, y)), Does.Contain(RoadMaterial.Pavement), $"{x}, {y}");
            // The hatching ends there, and no outer line goes on from between both.
            Assert.That(tiles.Look(new Vector2(-14.3f, -3.9f)).Concat(tiles.Look(new Vector2(-14.3f, -4.1f))),
                Does.Contain(RoadMaterial.WhiteHatch));
            Assert.That(designs.GetDesign(junction).GetTiles().Look(new Vector2(-13f, -3.9f)),
                Does.Not.Contain(RoadMaterial.White));
        }
    }
}
