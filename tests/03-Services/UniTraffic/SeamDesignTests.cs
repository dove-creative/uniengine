using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TrafficFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    // How Avenues go on into each other from end to end, and that others stay apart.
    [TestFixture, Category("UniTraffic")]
    public class SeamDesignTests
    {
        private static DesignManager Draw(params Avenue[] avenues)
        {
            var manager = new DesignManager();
            foreach (var avenue in avenues) manager.Add(avenue);
            manager.Update();
            return manager;
        }


        // Avenues that cross without a common lane are two grounds. Both keep all of their lines.
        [Test]
        public void AvenuesThatOnlyCrossStayApart()
        {
            var line = CreateLine(new Vector2(30f, -20f), new Vector2(30f, 20f));
            var (one, other) = (CreateAvenue(B, F), new Avenue(line, W, B, F));
            var designs = Draw(one, other);
            var tiles = designs.GetTiles();

            Assert.That(designs.GetNeighbors(designs.GetDesign(one)), Is.Empty);
            Assert.That(tiles.GetArea(RoadMaterial.Pavement), Is.EqualTo(2f * W * (Length + 40f)).Within(0.01f));
            foreach (var place in new Vector2[]
            {
                new(30f, 2.925f), new(30f, -2.925f), new(27.075f, 0f), new(32.925f, 0f),
            })
                Assert.That(tiles.Look(place), Does.Contain(RoadMaterial.White), $"{place}");
        }

        // Ends --------------------
        // The whole Avenue goes on in the next one, up to an angle of 60 degrees.
        [TestCase(0f)]
        [TestCase(12f)]
        [TestCase(-20f)]
        [TestCase(45f)]
        [TestCase(-59.9f)]
        public void AnAvenueGoesOnInTheNextOne(float angle)
        {
            var road = CreateAvenue(B, F, F);
            var node = road.Spine.AddNode((Length, 0f));
            var (sine, cosine) = MathF.SinCos(angle * MathF.PI / 180f);
            var next = new Avenue(new Segment(node, new Node(node.Position + new Vector2(cosine, sine) * 30f)));
            foreach (var lane in road.Lanes) next.Continue(lane);
            (road.Shoulder, next.Shoulder) = (0.5f, 0.5f);
            var designs = Draw(road, next);
            var tiles = designs.GetTiles();
            CheckSeenFromAbove(tiles);

            foreach (var x in new[] { -10f, -0.1f, 0.1f, 5f, 15f, 29f })
                CheckSection(tiles, new Section(-4.5f, ('B', W), ('F', W), ('F', W)), 0.5f,
                    side => GetPosition(x, side), $"{x}");
            CheckWithoutGaps(designs);
            // Right where both meet there is no gap.
            foreach (var x in new[] { -0.02f, -0.002f, 0.002f, 0.02f })
                for (float side = -4.9f; side < 5f; side += 0.1f)
                    Assert.That(tiles.Look(GetPosition(x, side)), Does.Contain(RoadMaterial.Pavement), $"{x}, {side}");

            Vector2 GetPosition(float x, float side) =>
                x < 0f ? new Vector2(Length + x, -side) : next.Spine.GetPosition((x, side));
        }

        // Some kilometers away a position is only known to a part of a millimeter, so the ends of two Avenues do not
        // lie exactly on the same line, and neither do the sides of a hatching.
        [Test]
        public void FarAwayThereAreNoGapsEither([Range(0.1f, 6f, 0.7f)] float angle)
        {
            var (sine, cosine) = MathF.SinCos(angle);
            var (way, start) = (new Vector2(cosine, sine), new Vector2(3500f, -2800f));
            var road = new Avenue(CreateLine(start, start + way * Length), W, B, F, F, F) { Shoulder = 0.5f };
            var outer = road.Lanes[3];
            road.RemoveLane(road.Split(outer, 25f));
            var place = outer.End.Position + way * 20f + GetRight(way) * 8f;
            var ramp = new Avenue(CreateLine(place, place + way * 10f + GetRight(way) * 17f), W, F) { Shoulder = 0.7f };
            road.Open(SpineSide.End, outer);
            var junction = new Junction();
            junction.AddLane(outer, ramp.Lanes[0]);
            var node = road.Spine.AddNode((Length, 0f));
            var next = new Avenue(CreateLine(node, node.Position + way * 30f + GetRight(way) * 4f)) { Shoulder = 0.5f };
            foreach (var lane in road.Lanes.Take(3)) next.Continue(lane);

            var designs = Draw(road, ramp, next);
            designs.Add(junction);
            designs.Update();
            CheckWithoutGaps(designs);
        }

        // The seam lies across the end of the first Avenue, also when only the way there turns.
        [Test]
        public void TheNextAvenueFollowsTheSeam()
        {
            var road = CreateAvenue(B, F, F);
            var node = road.Spine.AddNode((Length, 0f));
            var next = new Avenue(new Segment(node, new Node(new Vector2(90f, 0f))));
            foreach (var lane in road.Lanes) next.Continue(lane);
            var designs = Draw(road, next);
            var before = designs.GetDesign(next);

            ((Node)((Segment)road.Spine.Line).From).Position = new Vector2(0f, 9f);
            designs.Update();
            CheckNear(node.Position, new Vector2(Length, 0f));
            Assert.That(designs.GetDesign(next), Is.Not.SameAs(before));
            CheckWithoutGaps(designs);
        }

        // A hatching goes on, and only where nothing goes on it has a line across.
        [Test]
        public void AHatchingIsOpenWhereTheAvenueGoesOn()
        {
            var road = CreateAvenue(B, F, F);
            road.RemoveLane(road.Lanes[1]);
            var node = road.Spine.AddNode((Length, 0f));
            var next = new Avenue(new Segment(node, new Node(new Vector2(90f, 0f))));
            foreach (var lane in road.Lanes) next.Continue(lane);
            var tiles = Draw(road, next).GetTiles();

            foreach (var (x, isClosed) in new[] { (0.07f, true), (59.93f, false), (60.07f, false), (89.93f, true) })
                Assert.That(tiles.Look(new Vector2(x, 0f)).Contains(RoadMaterial.Yellow), Is.EqualTo(isClosed), $"{x}");
        }
    }
}
