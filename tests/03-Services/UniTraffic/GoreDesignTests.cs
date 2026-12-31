using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TrafficFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    // Lanes that leave an Avenue or come to it through a Junction, and the hatching between them and those that go on.
    [TestFixture, Category("UniTraffic")]
    public class GoreDesignTests
    {
        // Up to here there is a hatching between both.
        private const float WidestHatch = W * 2f / 3f;

        private class Scene
        {
            public Avenue Road;
            public Avenue Ramp;
            public Junction Junction;
            public DesignManager Designs = new();
            public Design Design => Designs.GetDesign(Junction);
        }

        // Some outer lanes of a road to the east leave after 25, or come to it from 35 on. The ramp begins farther away.
        private static Scene CreateRamp(bool isJoining, bool isRight, float shoulder, int count, params LaneDirection[] lanes)
        {
            var road = CreateAvenue(lanes);
            var outer = road.Lanes.Skip(isRight ? lanes.Length - count : 0).Take(count).ToArray();
            var (along, sign, side) = (isJoining ? 35f : 25f, isJoining ? -1f : 1f, isRight ? -1f : 1f);
            var left = outer.Select(lane =>
            {
                var rest = road.Split(lane, along);
                var isFirst = road.GetDirection(lane) == F != isJoining;
                road.RemoveLane(isFirst ? rest : lane);
                return isFirst ? lane : rest;
            }).ToArray();
            var end = road.Open(isJoining ? SpineSide.Start : SpineSide.End, left)
                .GetEnd(isJoining ? SpineSide.Start : SpineSide.End);

            var middle = left.Average(lane => road.Spine.GetPlace(lane.Start).Side);
            var near = new Vector2(along + 17f * sign, -middle + 5f * side);
            var far = near + new Vector2(12f * sign, 12f * side);
            var ramp = new Avenue(isJoining ? CreateLine(far, near) : CreateLine(near, far));
            var junction = new Junction();
            foreach (var lane in left)
            {
                var own = ramp.AddLane(road.GetDirection(lane), road.Spine.GetPlace(lane.Start).Side - middle, W);
                if (end.Inbound.Contains(lane)) junction.AddLane(lane, own);
                else junction.AddLane(own, lane);
            }

            (road.Shoulder, ramp.Shoulder) = (shoulder, shoulder);
            var scene = new Scene { Road = road, Ramp = ramp, Junction = junction };
            scene.Designs.Add(road);
            scene.Designs.Add(ramp);
            scene.Designs.Add(junction);
            scene.Designs.Update();
            return scene;
        }


        // Lanes --------------------
        [Test]
        public void AHatchingLiesBetweenUntilBothPart(
            [Values] bool isJoining, [Values] bool isRight, [Values(0f, 0.5f, 1.5f)] float shoulder, [Values(1, 2)] int count)
        {
            var scene = CreateRamp(isJoining, isRight, shoulder, count, isRight
                ? new[] { B, B, F, F, F } : new[] { B, B, B, F, F });
            var tiles = scene.Designs.GetTiles();
            CheckSeenFromAbove(tiles);
            CheckWithoutGaps(scene.Designs);
            Assert.That(scene.Junction.Lanes.Count, Is.EqualTo(count));

            // The outer side of what is left of the road, and the outer line of the ways beside it.
            var (edge, side) = ((2.5f - count) * W, isRight ? -1f : 1f);
            var way = scene.Junction.Lanes.SelectMany(lane => lane.Path.Hinges).Select(hinge => hinge.Position).ToArray();
            var (hatched, open) = (0, 0);
            for (float x = 0.25f; x < Length; x += 0.5f)
            {
                if (isJoining ? x > 34f : x < 26f) continue;
                var from = new Vector2(x, edge * side);
                Assert.That(tiles.Look(from - new Vector2(0f, 0.075f * side)), Does.Contain(RoadMaterial.White), $"{x}");
                var beside = way.Where(place => MathF.Abs(place.X - x) < 0.6f).ToArray();
                if (beside.Length == 0) continue;
                var gap = beside.Min(place => MathF.Abs(place.Y)) - W / 2f - edge;
                var found = tiles.Look(from + new Vector2(0f, side * 0.3f));
                if (gap > 0.7f && gap < WidestHatch - 0.3f) hatched++;
                else if (gap > WidestHatch + 1f) open++;
                else continue;
                Assert.That(found.Contains(RoadMaterial.WhiteHatch), Is.EqualTo(gap < WidestHatch), $"{x}, {gap}");
                if (gap < WidestHatch) Assert.That(found, Does.Contain(RoadMaterial.Pavement));
            }

            Assert.That((hatched > 3, open > 3), Is.EqualTo((true, true)), $"{hatched}, {open}");
        }

        // Where the lanes leave, the pavement goes on without a gap, and so does the outer line.
        [Test]
        public void TheRampGoesOnFromTheRoad([Values] bool isJoining, [Values(0f, 1f)] float shoulder)
        {
            var scene = CreateRamp(isJoining, true, shoulder, 1, B, F, F);
            var (tiles, x) = (scene.Designs.GetTiles(), isJoining ? 35f : 25f);

            foreach (var along in new[] { -0.05f, -0.01f, 0.01f, 0.05f })
            {
                for (float side = -1.45f; side < 1.45f + shoulder; side += 0.1f)
                    Assert.That(tiles.Look(new Vector2(x + along, -W - side)), Does.Contain(RoadMaterial.Pavement));
                Assert.That(tiles.Look(new Vector2(x + along, -1.5f * W + 0.075f)), Does.Contain(RoadMaterial.White));
            }
        }

        // Its color says whether the vehicles on both sides drive the same way.
        [TestCase(F, RoadMaterial.WhiteHatch), TestCase(B, RoadMaterial.YellowHatch)]
        public void TheHatchingHasTheColorOfTheLanes(LaneDirection inner, RoadMaterial material) => Assert.That(
            CreateRamp(false, true, 0.5f, 1, B, inner, F).Design.Hatchings.Single().Material, Is.EqualTo(material));

        // A road that ends in two others, with a hatching up to the ground between them.
        [TestCase(F, RoadMaterial.WhiteHatch), TestCase(B, RoadMaterial.YellowHatch)]
        public void AForkHasAHatchingInTheMiddle(LaneDirection left, RoadMaterial material)
        {
            var road = CreateAvenue(left, left, F, F);
            var junction = new Junction();
            var branches = new[] { 1f, -1f }.Select((side, i) =>
            {
                var (near, far) = (new Vector2(Length + 18f, side * 8f), new Vector2(Length + 35f, side * 22f));
                var branch = new Avenue(new Segment(new Node(near), new Node(far)), W, road.Lanes.Skip(2 * i).Take(2)
                    .Select(road.GetDirection).ToArray()) { Shoulder = 0.5f };
                foreach (var (lane, own) in road.Lanes.Skip(2 * i).Take(2).Zip(branch.Lanes))
                    if (road.GetDirection(lane) == F) junction.AddLane(lane, own);
                    else junction.AddLane(own, lane);
                return branch;
            }).ToArray();
            road.Shoulder = 0.5f;
            junction.Branches = branches.Select(branch => branch.GetEnd(SpineSide.Start)).ToArray();
            using var designs = new DesignManager();
            foreach (var avenue in branches.Prepend(road)) designs.Add(avenue);
            designs.Add(junction);
            designs.Update();
            CheckWithoutGaps(designs);
            var tiles = designs.GetTiles();
            CheckSeenFromAbove(tiles);

            Assert.That(designs.GetDesign(junction).Hatchings.Single().Material, Is.EqualTo(material));
            foreach (var (x, isHatched) in new[] { (Length + 9f, true), (Length + 12f, true), (Length + 30f, false) })
                Assert.That(tiles.Look(new Vector2(x, 0f)).Contains(material), Is.EqualTo(isHatched), $"{x}");
        }

        // Updates --------------------
        [Test]
        public void TheHatchingFollowsTheRamp()
        {
            var scene = CreateRamp(false, true, 0.5f, 1, B, F, F);
            var (road, design) = (scene.Designs.GetDesign(scene.Road), scene.Design);
            foreach (var end in new[] { ((Segment)scene.Ramp.Spine.Line).From, ((Segment)scene.Ramp.Spine.Line).To })
                ((Node)end).Position += new Vector2(5f, 2f);
            scene.Designs.Update();
            Assert.That(scene.Design, Is.Not.SameAs(design));
            Assert.That(scene.Design.Hatchings[0].Left.Segment.Length,
                Is.GreaterThan(design.Hatchings[0].Left.Segment.Length + 0.5f));
            Assert.That(scene.Designs.GetDesign(scene.Road), Is.SameAs(road));

            // Without the Junction the lane only ends there, and without the Opening it closes by itself.
            scene.Junction.Dispose();
            scene.Road.Close(scene.Road.Openings.Single());
            scene.Ramp.Dispose();
            scene.Designs.Update();
            Assert.That(scene.Designs.Designs, Is.EqualTo(new[] { scene.Designs.GetDesign(scene.Road) }));
            var section = new Section(-4.5f, ('B', W), ('F', W), ('f', W * Fade(28f, 25f, 34f)));
            CheckSection(scene.Designs.GetTiles(), section, 0.5f, side => new Vector2(28f, -side), "28");
        }

        // Where all lanes have been removed, nothing is left of the Opening.
        [Test]
        public void AnOpeningEndsWithItsLanes()
        {
            var scene = CreateRamp(false, true, 0.5f, 1, B, F, F);
            var (lane, opening) = (scene.Road.Lanes[2], scene.Road.Openings.Single());
            Assert.That((opening.Side, opening.IsRight, opening.Lanes.Single()),
                Is.EqualTo(((SpineSide?)SpineSide.End, true, (lane, (Lane)null))));
            Assert.Throws<InvalidOperationException>(() => scene.Road.MoveNode(lane.End, (20f, 3f)));
            scene.Road.RemoveLane(lane);
            Assert.That((scene.Road.Openings.Count, scene.Junction.Lanes.Count), Is.EqualTo((0, 0)));
            Assert.DoesNotThrow(scene.Designs.Update);
        }
    }
}
