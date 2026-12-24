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
    // What lies between two Avenues whose lanes go on into each other.
    [TestFixture, Category("UniTraffic")]
    public class JointDesignTests
    {
        // Up to here there is a hatching between both.
        private const float WidestHatch = W * 2f / 3f;

        private static DesignManager Draw(params Avenue[] avenues)
        {
            var manager = new DesignManager();
            foreach (var avenue in avenues) manager.Add(avenue);
            manager.Update();
            return manager;
        }

        // The outer lane of a road to the east leaves to the right after 25, along a curve. The roads can also go the
        // other way, so that it joins.
        private static (Avenue Road, Avenue Ramp) CreateRamp(
            bool isJoining, float shoulder, params LaneDirection[] lanes)
        {
            var road = CreateAvenue(lanes);
            var outer = road.Lanes[^1];
            var rest = road.Split(outer, isJoining ? 35f : 25f);
            road.RemoveLane(isJoining == (road.GetDirection(outer) == F) ? outer : rest);
            var side = road.Spine.GetPlace(outer.IsRemoved ? rest.Start : outer.Start).Side;
            var last = road.Lanes.Single(lane => road.Spine.GetPlace(lane.Start).Side == side);
            var isStart = road.GetDirection(last) == F == isJoining;
            var node = isStart ? last.Start : last.End;

            var (place, sign) = (node.Position, isJoining ? -1f : 1f);
            var line = CreateCurve(
                node, place + new Vector2(15f * sign, 0f), new Node(place + new Vector2(30f * sign, -25f)));
            var ramp = new Avenue(line);
            ramp.Continue(last);
            (road.Shoulder, ramp.Shoulder) = (shoulder, shoulder);

            return (road, ramp);
        }

        // Splits --------------------
        // Between the outer line of the road and the one of the ramp there is a hatching while they are near to each
        // other. Then there is ground, as far as the shoulders leave some.
        [Test]
        public void AHatchingLiesBetweenUntilBothSplit(
            [Values] bool isJoining, [Values(0f, 0.5f, 1.5f)] float shoulder)
        {
            var (road, ramp) = CreateRamp(isJoining, shoulder, B, B, F, F, F);
            var designs = Draw(road, ramp);
            var tiles = designs.GetTiles();
            CheckSeenFromAbove(tiles);
            var side = isJoining ? W / 2f : -W / 2f;
            // The left side of a ramp to the right.
            var outline = Enumerable.Range(0, 2001)
                .Select(i => ramp.Spine.GetPosition((ramp.Spine.Length * i / 2000f, side))).ToArray();
            var (hatched, open) = (0, 0);

            for (float x = 0.25f; x < Length; x += 0.5f)
            {
                // The outer line of what is left of the road, and the way down to the nearest place of the ramp.
                var from = new Vector2(x, -1.5f * W);
                var to = GetNearest(from);
                var gap = Vector2.Distance(from, to);
                if (gap < 0.4f || (isJoining ? x > 35f : x < 25f)) continue;

                foreach (var rate in new[] { 0.3f, 0.5f, 0.7f })
                {
                    var point = Vector2.Lerp(from, to, rate);
                    var found = tiles.Look(point);
                    var isHatched = gap < WidestHatch;
                    if (MathF.Abs(gap - WidestHatch) < 0.1f) continue;
                    var toShoulder = MathF.Min(from.Y - point.Y, Vector2.Distance(point, GetNearest(point))) - shoulder;
                    if (isHatched) Assert.That(found, Does.Contain(RoadMaterial.Pavement), $"{x}");
                    // Both shoulders start to part along the way from one to the other, and are a bit narrower there.
                    else if (MathF.Abs(toShoulder) > (gap - 2f * shoulder is > -0.1f and < 1f ? 0.3f : 0.05f))
                        Assert.That(found.Contains(RoadMaterial.Pavement), Is.EqualTo(toShoulder < 0f), $"{x}, {rate}");
                    Assert.That(found.Contains(RoadMaterial.WhiteHatch), Is.EqualTo(isHatched), $"{x}, {rate}");
                }

                if (gap < WidestHatch) hatched++;
                else open++;
                // Both lines go on along the hatching and behind it.
                Assert.That(tiles.Look(from + new Vector2(0f, 0.075f)), Does.Contain(RoadMaterial.White));
                Assert.That(tiles.Look(to - Vector2.Normalize(from - to) * 0.075f), Does.Contain(RoadMaterial.White));
            }

            Assert.That((hatched > 8, open > 20), Is.EqualTo((true, true)), $"{hatched}, {open}");
            Assert.That(designs.GetJointDesign(ramp, road), Is.SameAs(designs.GetJointDesign(road, ramp)));

            CheckWithoutGaps(designs);

            Vector2 GetNearest(Vector2 point) =>
                outline.Aggregate((one, other) =>
                    Vector2.DistanceSquared(one, point) <= Vector2.DistanceSquared(other, point) ? one : other);
        }

        // The outer lines go on from those of the hatching, whichever Avenue comes first. Only next to the split both
        // still have a dashed one.
        [Test]
        public void ALineDoesNotStopWithTheHatching([Values] bool isJoining, [Values] bool isRampFirst)
        {
            var (road, ramp) = CreateRamp(isJoining, 0.5f, B, F, F);
            var tiles = (isRampFirst ? Draw(ramp, road) : Draw(road, ramp)).GetTiles();

            for (float x = isJoining ? 0.1f : 26.5f; x < (isJoining ? 33.5f : 59.9f); x += 0.003f)
                Assert.That(tiles.Look(new Vector2(x, -W / 2f + 0.075f)), Does.Contain(RoadMaterial.White), $"{x}");
            for (float along = 2f; along < ramp.Spine.Length - 0.1f; along += 0.003f)
                Assert.That(tiles.Look(ramp.Spine.GetPosition((along, (isJoining ? 1f : -1f) * (W / 2f - 0.075f)))),
                    Does.Contain(RoadMaterial.White), $"{along}");
        }

        // Before the split the outer line of the road goes on into the one of the ramp, and the pavement has no gap.
        [Test]
        public void TheRampGoesOnFromTheRoad([Values] bool isJoining, [Values(0f, 1f)] float shoulder)
        {
            var (road, ramp) = CreateRamp(isJoining, shoulder, B, F, F);
            var tiles = Draw(road, ramp).GetTiles();
            var x = isJoining ? 35f : 25f;

            foreach (var along in new[] { -0.05f, -0.01f, 0.01f, 0.05f })
            {
                for (float side = -1.45f - shoulder; side < 1.45f + shoulder; side += 0.1f)
                    Assert.That(tiles.Look(new Vector2(x + along, -W - side)), Does.Contain(RoadMaterial.Pavement));
                Assert.That(tiles.Look(new Vector2(x + along, -1.5f * W + 0.075f)), Does.Contain(RoadMaterial.White));
            }
        }

        // Its color says whether the vehicles on both sides drive the same way.
        [TestCase(F, RoadMaterial.WhiteHatch)]
        [TestCase(B, RoadMaterial.YellowHatch)]
        public void AForkHasAHatchingInTheMiddle(LaneDirection left, RoadMaterial material)
        {
            var road = CreateAvenue(left, left, F, F);
            var branches = new[] { -W, W }.Select((side, i) =>
            {
                var node = road.Spine.AddNode((Length, side));
                var branch = new Avenue(CreateCurve(
                    node, node.Position + new Vector2(15f, 0f), new Node(new Vector2(95f, -7f * side))));
                foreach (var lane in road.Lanes.Skip(2 * i).Take(2)) branch.Continue(lane);
                branch.Shoulder = 0.5f;
                return branch;
            }).ToArray();
            road.Shoulder = 0.5f;
            var designs = Draw(road, branches[0], branches[1]);
            var tiles = designs.GetTiles();
            CheckSeenFromAbove(tiles);

            CheckWithoutGaps(designs);

            // Both Avenues go on from the same place, so there is a joint between them, too.
            var joint = designs.GetJointDesign(branches[0], branches[1]);
            Assert.That(joint.Hatchings.Single().Material, Is.EqualTo(material));
            Assert.That(designs.GetJointDesign(road, branches[0]).IsEmpty);

            var solid = material == RoadMaterial.WhiteHatch ? RoadMaterial.White : RoadMaterial.Yellow;
            var outline = Enumerable.Range(0, 1001)
                .Select(i => branches[0].Spine.GetPosition((branches[0].Spine.Length * i / 1000f, W))).ToArray();
            for (float x = Length + 0.3f; x < 95f; x += 0.5f)
            {
                var half = outline.OrderBy(position => MathF.Abs(position.X - x)).First().Y;
                if (half < 0.1f || MathF.Abs(2f * half - WidestHatch) < 0.2f) continue;
                Assert.That(
                    tiles.Look(new Vector2(x, 0f)).Contains(material), Is.EqualTo(2f * half < WidestHatch), $"{x}");
                foreach (var sign in new[] { 1f, -1f })
                    Assert.That(tiles.Look(new Vector2(x, sign * (half + 0.075f))),
                        Does.Contain(2f * half < WidestHatch ? solid : RoadMaterial.White), $"{x}");
            }
        }

        // Attached --------------------
        // The Spines go beside each other, so the lanes touch as if they were in one Avenue.
        [TestCase(F, RoadMaterial.WhiteDashed)]
        [TestCase(B, RoadMaterial.Yellow)]
        public void AvenuesWithAJointCanLieBesideEachOther(LaneDirection left, RoadMaterial line)
        {
            var road = CreateAvenue(left, F);
            var outer = road.Lanes[1];
            road.RemoveLane(road.Split(outer, 20f));
            var beside = new Avenue(new Segment(outer.End, new Node(new Vector2(Length, -W / 2f))));
            beside.Continue(outer);
            (road.Shoulder, beside.Shoulder) = (1f, 1f);
            var designs = Draw(road, beside);
            var tiles = designs.GetTiles();

            for (float along = 0.4f; along < Length; along += 0.7f)
                CheckSection(tiles, new Section(-W, (left == F ? 'F' : 'B', W), ('F', W)), 1f,
                    side => new Vector2(along, -side), $"{along}");
            CheckWithoutGaps(designs);
            var common = designs.GetJointDesign(road, beside).Lines.Single();
            Assert.That(common.Material, Is.EqualTo(line));
            // The dashes go on along the Spine of the first one.
            var points = common.Path.GetPoints().ToArray();
            foreach (var point in points)
                Assert.That(point.Pattern.Y, Is.EqualTo(point.Position.X).Within(1e-3f));
            Assert.That(points[0].Position.X, Is.EqualTo(20f).Within(0.01f));
            Assert.That(points[^1].Position.X, Is.EqualTo(Length).Within(0.01f));
        }

        // Without a joint both keep their shoulders and their white lines, even where they touch.
        [Test]
        public void AvenuesWithoutAJointAreNotAttached()
        {
            var one = new Avenue(CreateLine(new Vector2(0f, 1.5f), new Vector2(Length, 1.5f)), W, F) { Shoulder = 1f };
            var other = new Avenue(CreateLine(new Vector2(0f, -1.5f), new Vector2(Length, -1.5f)), W, F);
            var designs = Draw(one, other);
            var tiles = designs.GetTiles();

            Assert.That(designs.GetJointDesign(one, other), Is.Null);
            Assert.That(designs.Designs.Count, Is.EqualTo(2));
            foreach (var y in new[] { 0.075f, -0.075f })
                Assert.That(tiles.Look(new Vector2(30f, y)), Does.Contain(RoadMaterial.White));
            Assert.That(tiles.GetArea(RoadMaterial.Pavement), Is.EqualTo((2f * W + 2f) * Length).Within(0.01f));
        }

        // Overlaps --------------------
        // A ramp that comes back over its road is one ground with it. An outer line is only there where nothing of the
        // other one lies beside it, and nothing lies twice.
        [Test]
        public void OnlyWhatIsLeftOfTheOutlinesHasALine([Values(0f, 0.5f)] float shoulder)
        {
            var road = CreateAvenue(B, F, F);
            var outer = road.Lanes[2];
            road.RemoveLane(road.Split(outer, 15f));
            // To the right, and back to the left behind 40.
            var entry = new CubicBezierShaper().CreateEntry();
            entry.Values[ShaperValues.TargetSegmentLength] = 0.5f;
            entry.Handles.Add(new ControlHandle(new Vector2(40f, -3f)));
            entry.Handles.Add(new ControlHandle(new Vector2(45f, -30f)));
            var ramp = new Avenue(new Segment(outer.End, new Node(new Vector2(45f, 20f)), entry));
            ramp.Continue(outer);
            (road.Shoulder, ramp.Shoulder) = (shoulder, shoulder);
            var designs = Draw(road, ramp);
            var tiles = designs.GetTiles();
            CheckSeenFromAbove(tiles);

            var (hidden, painted) = (0, 0);
            foreach (var (avenue, other, sides) in new[]
            {
                (road, ramp, (-4.5f, 1.5f)), (ramp, road, (-1.5f, 1.5f)),
            })
                foreach (var (side, sign) in new[] { (sides.Item1, -1f), (sides.Item2, 1f) })
                    for (float along = 32f; along < avenue.Spine.Length; along += 0.37f)
                    {
                        var isInside = IsOn(other, avenue.Spine.GetPosition((along, side + sign * 0.3f)));
                        if (isInside != IsOn(other, avenue.Spine.GetPosition((along, side - sign * 0.3f)))) continue;
                        var found = tiles.Look(avenue.Spine.GetPosition((along, side - sign * 0.075f)));
                        Assert.That(found, Does.Contain(RoadMaterial.Pavement));
                        Assert.That(found.Contains(RoadMaterial.White), Is.EqualTo(!isInside), $"{along}, {side}");
                        if (isInside) hidden++;
                        else painted++;
                    }
            Assert.That((hidden > 30, painted > 100), Is.EqualTo((true, true)), $"{hidden}, {painted}");

            var parts = designs.Designs.SelectMany(design => design.Pavement).ToArray();
            Assert.That(tiles.GetArea(RoadMaterial.Pavement), Is.EqualTo(Area.Unite(parts).GetArea()).Within(0.01f));
            Assert.That(tiles.GetArea(RoadMaterial.Pavement),
                Is.LessThan(parts.Sum(part => Area.Unite(part).GetArea()) - 15f));

            // Between its outer lines, as far as it is known.
            static bool IsOn(Avenue avenue, Vector2 position)
            {
                var (nearest, along) = (float.PositiveInfinity, 0f);
                for (float place = 0f; place < avenue.Spine.Length; place += 0.2f)
                {
                    var distance = Vector2.Distance(avenue.Spine.GetPosition((place, 0f)), position);
                    if (distance < nearest) (nearest, along) = (distance, place);
                }

                var side = Vector2.Dot(position - avenue.Spine.GetPosition((along, 0f)),
                    GetRight(avenue.Spine.GetDirection(along)));
                return avenue.Lanes.Select(avenue.GetWay)
                    .Where(way => way.From.Along <= along && along <= way.To.Along)
                    .Any(way => MathF.Abs(way.GetSide(along) - side) < W / 2f);
            }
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
            var place = outer.End.Position;
            var ramp = new Avenue(CreateCurve(
                outer.End, place + way * 15f, new Node(place + way * 30f + GetRight(way) * 25f))) { Shoulder = 0.7f };
            ramp.Continue(outer);
            var node = road.Spine.AddNode((Length, 0f));
            var next = new Avenue(CreateLine(node, node.Position + way * 30f + GetRight(way) * 4f)) { Shoulder = 0.5f };
            foreach (var lane in road.Lanes.Take(3)) next.Continue(lane);

            CheckWithoutGaps(Draw(road, ramp, next));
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

        // Updates --------------------
        [Test]
        public void AJointFollowsBothAvenues()
        {
            var (road, ramp) = CreateRamp(false, 0.5f, B, F, F);
            var designs = Draw(road, ramp);
            var (one, other, joint) = (
                designs.GetDesign(road), designs.GetDesign(ramp), designs.GetJointDesign(road, ramp));

            // The road stays as it is, but the hatching depends on where the ramp goes.
            ((Node)((Segment)ramp.Spine.Line).To).Position += new Vector2(5f, 10f);
            designs.Update();
            Assert.That(designs.GetDesign(ramp), Is.Not.SameAs(other));
            Assert.That(designs.GetJointDesign(road, ramp), Is.Not.SameAs(joint));
            Assert.That(designs.GetJointDesign(road, ramp).Max.X, Is.GreaterThan(joint.Max.X + 0.5f));
            Assert.That(designs.GetDesign(road), Is.SameAs(one));

            // Without the ramp the road closes by itself.
            ramp.Dispose();
            designs.Update();
            Assert.That(designs.GetJointDesign(road, ramp), Is.Null);
            Assert.That(designs.Designs, Is.EqualTo(new[] { designs.GetDesign(road) }));
            var section = new Section(-4.5f, ('B', W), ('F', W), ('f', W * Fade(28f, 25f, 34f)));
            CheckSection(designs.GetTiles(), section, 0.5f, side => new Vector2(28f, -side), "28");
        }
    }
}
