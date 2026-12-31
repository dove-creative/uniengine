using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;
using static BlackThunder.UniEngine.Tests.TrafficFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class BuilderTests
    {
        private static readonly RoadMaterial[] _materials =
            Enum.GetValues(typeof(RoadMaterial)).Cast<RoadMaterial>().ToArray();

        // A road with a ramp, hatchings and a junction, on both sides of 0.
        private static (DesignManager Designs, Avenue Ramp) CreateScene()
        {
            var road = new Avenue(CreateLine(new Vector2(-31f, -13f), new Vector2(24f, 5f)), W, B, B, F, F, F)
            {
                Shoulder = 0.7f,
            };
            var rest = road.Split(road.Lanes[4], 22f);
            road.RemoveLane(rest);
            var middle = road.Split(road.Lanes[2], 15f);
            road.Split(middle, 40f);
            road.RemoveLane(middle);
            var ramp = new Avenue(CreateLine(new Vector2(6f, -13f), new Vector2(17f, -29f)), W, F) { Shoulder = 0.7f };
            road.Open(SpineSide.End, road.Lanes[4]);
            var exit = new Junction();
            exit.AddLane(road.Lanes[4], ramp.Lanes[0]);

            var next = new Avenue(CreateLine(new Vector2(47.3f, 4.9f), new Vector2(75f, 4.9f)), W, B, F)
            {
                Shoulder = 0.7f,
            };
            var other = new Avenue(CreateLine(new Vector2(36.2f, 20f), new Vector2(36.2f, 39f)), W, B, F);
            var junction = new Junction { HasBox = true };
            junction.ConnectLanes(
                road.GetEnd(SpineSide.End), next.GetEnd(SpineSide.Start), other.GetEnd(SpineSide.Start));
            junction.AddGuide(junction.Lanes[0]);

            var designs = new DesignManager();
            foreach (var avenue in new[] { road, ramp, next, other }) designs.Add(avenue);
            designs.Add(junction);
            designs.Add(exit);
            return (designs, ramp);
        }

        private static BuilderManager Build(DesignManager designs, float size)
        {
            var manager = new BuilderManager(new Model(), designs, size);
            manager.Update();
            return manager;
        }

        // Cuts --------------------
        // However the ground is divided, it looks the same as the Designs themselves.
        [Test]
        public void TheRegionsTogetherLookLikeTheDesigns([Values(3.7f, 20f, 1000f)] float size)
        {
            var (designs, _) = CreateScene();
            var manager = Build(designs, size);
            var tiles = manager.Builders.SelectMany(builder => Tile.Create(builder.Element)).ToArray();
            var expected = designs.GetTiles();
            CheckSeenFromAbove(tiles);

            foreach (var material in _materials)
            {
                Assert.That(expected.GetArea(material), Is.GreaterThan(0f), $"{material}");
                Assert.That(
                    tiles.GetArea(material), Is.EqualTo(expected.GetArea(material)).Within(0.01f), $"{material}");
            }

            // Nothing lies twice where the Designs lie on each other.
            var pavement = designs.Designs.SelectMany(design => design.Pavement).ToArray();
            Assert.That(tiles.GetArea(RoadMaterial.Pavement),
                Is.EqualTo(Area.Unite(pavement).GetArea()).Within(0.01f));

            // The pattern goes on over the cuts.
            foreach (var tile in tiles.Where((_, i) => i % 7 == 0 || size > 20f))
            {
                var middle = tile.Corners.Aggregate(Vector2.Zero, (sum, corner) => sum + corner.Position) / 3f;
                var pattern = tile.Corners.Aggregate(Vector2.Zero, (sum, corner) => sum + corner.Pattern) / 3f;
                if (tile.Area < 0.001f) continue;
                Assert.That(expected.Where(each => each.Material == tile.Material && each.Covers(middle))
                    .Select(each => GetPattern(each, middle)).Min(each => Vector2.Distance(each, pattern)),
                    Is.LessThan(0.005f), $"{tile.Material} at {middle}");
            }
        }

        private static Vector2 GetPattern(Tile tile, Vector2 position)
        {
            var (a, b, c) = (tile.Corners[0], tile.Corners[1], tile.Corners[2]);
            var (one, other, way) = (b.Position - a.Position, c.Position - a.Position, position - a.Position);
            var area = one.X * other.Y - one.Y * other.X;
            var (rate, rest) = (
                (way.X * other.Y - way.Y * other.X) / area, (one.X * way.Y - one.Y * way.X) / area);
            return a.Pattern + (b.Pattern - a.Pattern) * rate + (c.Pattern - a.Pattern) * rest;
        }

        [Test]
        public void EveryRegionIsCutAtItsBorder()
        {
            const float size = 8f;
            var manager = Build(CreateScene().Designs, size);
            Assert.That(manager.Builders.Select(builder => (builder.Left, builder.Bottom)), Is.Unique);

            foreach (var builder in manager.Builders)
            {
                Assert.That((builder.Width, builder.Height), Is.EqualTo((size, size)));
                Assert.That((builder.Left % size, builder.Bottom % size), Is.EqualTo((0f, 0f)));
                foreach (var vertex in GetVertices(builder.Element))
                {
                    Assert.That(vertex.Position.X, Is.InRange(builder.Left, builder.Left + size));
                    Assert.That(vertex.Position.Z, Is.InRange(builder.Bottom, builder.Bottom + size));
                }
            }
        }

        // On both sides of a border lie the same corners with the same patterns, so there is no gap and no step.
        [Test]
        public void NeighborsHaveTheSameCorners()
        {
            const float size = 8f;
            var manager = Build(CreateScene().Designs, size);
            var checkedCorners = 0;

            foreach (var builder in manager.Builders)
                foreach (var isAcross in new[] { true, false })
                {
                    var border = (isAcross ? builder.Left : builder.Bottom) + size;
                    var other = manager.Builders.FirstOrDefault(each => isAcross
                        ? each.Left == border && each.Bottom == builder.Bottom
                        : each.Bottom == border && each.Left == builder.Left);
                    var (own, beside) = (FindCorners(builder), other == null ? new() : FindCorners(other));
                    Assert.That(own.Keys, Is.EquivalentTo(beside.Keys), $"{builder.Left}, {builder.Bottom}");
                    foreach (var (corner, patterns) in own)
                        foreach (var pattern in patterns)
                            Assert.That(
                                beside[corner].Min(each => Vector2.Distance(each, pattern)), Is.LessThan(1e-4f));
                    checkedCorners += own.Count;

                    // Those of the triangles that have a whole side at the border.
                    Dictionary<(int, Vector3), HashSet<Vector2>> FindCorners(RoadBuilder region)
                    {
                        var corners = new Dictionary<(int, Vector3), HashSet<Vector2>>();
                        foreach (var face in GetFaces(region.Element))
                            for (int i = 0; i < 3; i++)
                            {
                                var (from, to) = (face.Vertices[i].Position, face.Vertices[(i + 1) % 3].Position);
                                if ((isAcross ? from.X : from.Z) != border || (isAcross ? to.X : to.Z) != border)
                                    continue;
                                if (Vector3.Distance(from, to) < 0.01f) continue;
                                var ends = new[] { (from, face.UVs[i]), (to, face.UVs[(i + 1) % 3]) };
                                foreach (var (corner, pattern) in ends)
                                {
                                    var key = (face.Material, corner);
                                    if (!corners.TryGetValue(key, out var patterns)) corners[key] = patterns = new();
                                    patterns.Add(pattern);
                                }
                            }

                        return corners;
                    }
                }

            Assert.That(checkedCorners, Is.GreaterThan(100));
        }

        [Test]
        public void WhatLiesAboveIsALittleHigher()
        {
            var manager = Build(CreateScene().Designs, 1000f);
            Assert.That(manager.Builders.Count, Is.EqualTo(4));
            var heights = manager.Builders.SelectMany(builder => GetFaces(builder.Element))
                .GroupBy(face => (RoadMaterial)face.Material)
                .ToDictionary(group => group.Key, group => group
                    .SelectMany(face => face.Vertices).Select(vertex => vertex.Position.Y).Distinct().Single());

            Assert.That(heights[RoadMaterial.Pavement], Is.Zero);
            foreach (var hatch in new[] { RoadMaterial.WhiteHatch, RoadMaterial.YellowHatch })
                Assert.That(heights[hatch], Is.GreaterThan(0f).And.LessThan(heights[RoadMaterial.White]));
            Assert.That(heights[RoadMaterial.Yellow], Is.GreaterThan(heights[RoadMaterial.White]).And.LessThan(0.02f));
        }

        // Updates --------------------
        [Test]
        public void OnlyRegionsWithAChangeAreBuiltAgain()
        {
            var (designs, ramp) = CreateScene();
            var manager = Build(designs, 10f);
            var before = manager.Builders.ToDictionary(builder => builder, builder => builder.Element);
            Assert.That(manager.Update(), Is.Empty);

            // The ramp is another one, and so is the Junction with the road, but not the road beside it.
            var old = designs.Designs.ToArray();
            ramp.Shoulder = 1.2f;
            var built = manager.Update();
            var changed = old.Except(designs.Designs).Concat(designs.Designs.Except(old)).ToArray();
            Assert.That(designs.Designs.Except(old).Count(), Is.EqualTo(2));

            Assert.That(built, Is.Unique.And.Not.Empty);
            foreach (var (builder, element) in before)
            {
                var isNear = changed.Any(design => design.Min.X < builder.Left + 10f && design.Max.X > builder.Left
                    && design.Min.Y < builder.Bottom + 10f && design.Max.Y > builder.Bottom);
                Assert.That(built.Contains(builder), Is.EqualTo(isNear));
                Assert.That(builder.Element == element, Is.EqualTo(!built.Contains(builder)));
                if (built.Contains(builder)) Assert.That(element.IsDisposed);
            }
            Assert.That(before.Keys.Any(builder => !built.Contains(builder)));
            CheckLikeNew(manager);
        }

        // It looks like one that was made now.
        private static void CheckLikeNew(BuilderManager manager)
        {
            var other = Build(manager.Designs, manager.Size);
            var (own, others) = (Describe(manager), Describe(other));
            Assert.That(own.Keys, Is.EquivalentTo(others.Keys));
            foreach (var region in own.Keys) Assert.That(own[region], Is.EqualTo(others[region]));
            Assert.That(manager.Model.Elements, Is.EquivalentTo(manager.Builders.Select(builder => builder.Element)));

            static Dictionary<(float, float), string[]> Describe(BuilderManager manager) => manager.Builders
                .ToDictionary(
                    builder => (builder.Left, builder.Bottom), builder => StructureFixture.Describe(builder.Element));
        }

        // Two roads beside each other with wide shoulders are one ground as long as they go to the same junction, also
        // far away from it.
        [Test]
        public void RegionsKnowWhatHangsTogether()
        {
            var roads = new[] { 0f, 8f }.Select(y => CreateLine(new Vector2(-44f, y), new Vector2(7f, y)))
                .Select(line => new Avenue(line, W, B, F) { Shoulder = 1.5f }).ToArray();
            var junction = new Junction();
            junction.AddLane(roads[0].GetEnd(SpineSide.End).Inbound[0], roads[1].GetEnd(SpineSide.End).Outbound[0]);
            var designs = new DesignManager();
            foreach (var road in roads) designs.Add(road);
            designs.Add(junction);
            var manager = Build(designs, 10f);
            var region = manager.Builders.Single(builder => (builder.Left, builder.Bottom) == (-40f, 0f));
            Assert.That(Tile.Create(region.Element).GetArea(RoadMaterial.Pavement), Is.EqualTo(100f).Within(0.01f));

            designs.Remove(junction);
            Assert.That(manager.Update(), Does.Contain(region));
            Assert.That(Tile.Create(region.Element).GetArea(RoadMaterial.Pavement), Is.EqualTo(110f).Within(0.01f));
            CheckLikeNew(manager);
        }

        [Test]
        public void ARegionEndsWithTheLastThingInIt()
        {
            var designs = new DesignManager();
            var line = CreateLine(new Vector2(2f, 5f), new Vector2(38f, 5f));
            designs.Add(new Avenue(line, W, F));
            var manager = Build(designs, 10f);
            Assert.That(manager.Builders.Select(builder => builder.Left).OrderBy(left => left),
                Is.EqualTo(new[] { 0f, 10f, 20f, 30f }));

            ((Node)line.To).Position = new Vector2(18f, 5f);
            var built = manager.Update();
            Assert.That(built.Where(builder => builder.Element == null).Select(builder => builder.Left),
                Is.EquivalentTo(new[] { 20f, 30f }));
            CheckLikeNew(manager);

            line.Dispose();
            Assert.That(manager.Update().All(builder => builder.Element == null));
            Assert.That((manager.Builders.Count, manager.Model.Elements.Count, designs.Designs.Count),
                Is.EqualTo((0, 0, 0)));
        }

        // Lifetime --------------------
        [Test]
        public void TheMeshesEndWithTheManager()
        {
            var (designs, _) = CreateScene();
            var model = new Model();
            var other = model.CreateElement();
            var manager = new BuilderManager(model, designs, 10f);
            manager.Update();
            Assert.That(model.Elements.Count, Is.EqualTo(manager.Builders.Count + 1));

            manager.Dispose();
            manager.Dispose();
            Assert.That(model.Elements, Is.EqualTo(new[] { other }));
            Assert.That((manager.IsDisposed, manager.Builders.Count, designs.Designs.Count > 0),
                Is.EqualTo((true, 0, true)));
            Assert.Throws<ObjectDisposedException>(() => manager.Update());

            // The Model can end first.
            var second = new BuilderManager(new Model(), designs, 10f);
            second.Update();
            second.Model.Dispose();
            Assert.DoesNotThrow(() => second.Dispose());
        }

        [Test]
        public void AManagerNeedsAModelAndASize()
        {
            var designs = new DesignManager();
            var disposed = new Model();
            disposed.Dispose();

            Assert.Throws<ArgumentNullException>(() => new BuilderManager(null, designs, 10f));
            Assert.Throws<ArgumentNullException>(() => new BuilderManager(new Model(), null, 10f));
            Assert.Throws<ObjectDisposedException>(() => new BuilderManager(disposed, designs, 10f));
            foreach (var size in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => new BuilderManager(new Model(), designs, size));
        }

        // Designs --------------------
        // An Avenue only knows itself. Each Junction, with everything that comes there, belongs to it.
        [Test]
        public void ADesignKnowsWhatItHangsTogetherWith()
        {
            var (designs, ramp) = CreateScene();
            designs.Update();
            var exit = ramp.Lanes[0].Previous[0].Junction;
            var road = exit.Lanes.Single().Previous[0].Avenue;
            var junction = road.Lanes.SelectMany(lane => lane.Next)
                .First(lane => lane.Junction != null && lane.Junction != exit).Junction;
            var ends = junction.Ends.Select(end => designs.GetDesign(end.Avenue)).ToArray();
            var beside = designs.GetDesign(exit);

            Assert.That(designs.GetNeighbors(designs.GetDesign(ramp)),
                Is.EquivalentTo(new[] { designs.GetDesign(road), beside }));
            Assert.That(designs.GetNeighbors(beside),
                Is.EquivalentTo(new[] { designs.GetDesign(road), designs.GetDesign(ramp) }));
            Assert.That(designs.GetNeighbors(designs.GetDesign(junction)), Is.EquivalentTo(ends));
            Assert.That(designs.GetNeighbors(designs.GetDesign(road)), Is.EquivalentTo(ends
                .Append(designs.GetDesign(junction)).Append(beside).Append(designs.GetDesign(ramp))
                .Where(design => design != designs.GetDesign(road))));

            designs.Remove(junction);
            designs.Update();
            Assert.That(designs.GetNeighbors(designs.GetDesign(road)),
                Is.EquivalentTo(new[] { beside, designs.GetDesign(ramp) }));
        }

        // The outer lines go along the outline of its area, and everything ends with it.
        [Test]
        public void ADesignIsMadeOfSegments()
        {
            var avenue = CreateAvenue(B, F);
            avenue.Shoulder = 1f;
            var designs = new DesignManager();
            designs.Add(avenue);
            designs.Update();
            var design = designs.GetDesign(avenue);
            var (area, pavement) = (design.Areas.Single(), design.Pavement.Single());

            Assert.That((area.Min, area.Max), Is.EqualTo((new Vector2(0f, -W), new Vector2(Length, W))));
            Assert.That((pavement.Min, pavement.Max), Is.EqualTo((area.Min - Vector2.UnitY, area.Max + Vector2.UnitY)));
            var outer = design.Lines.Where(line => line.IsOuter).ToArray();
            Assert.That(outer.Length, Is.EqualTo(2));
            foreach (var line in outer)
            {
                Assert.That(area.Outline, Does.Contain(line.Path.Segment));
                Assert.That((line.Path.Segment.Length, line.Path.Pattern.Count), Is.EqualTo((Length, 2)));
            }

            var center = design.Lines.Single(line => !line.IsOuter).Path.Segment;
            avenue.Shoulder = 2f;
            designs.Update();
            Assert.That((center.IsDisposed, center.Hinges.Count), Is.EqualTo((true, 0)));
            center = designs.GetDesign(avenue).Lines.Single(line => !line.IsOuter).Path.Segment;
            designs.Dispose();
            designs.Dispose();
            Assert.That((center.IsDisposed, designs.Designs.Count, avenue.IsDisposed), Is.EqualTo((true, 0, false)));
            Assert.Throws<ObjectDisposedException>(() => designs.Update());
        }

        [Test]
        public void ADesignManagerHasEverythingOnce()
        {
            var (avenue, junction) = (CreateAvenue(F), new Junction());
            var designs = new DesignManager();
            designs.Add(avenue);
            designs.Add(junction);

            // Nothing is to be seen before the first update, and a Junction alone has nothing to show.
            Assert.That((designs.Designs.Count, designs.GetDesign(avenue)), Is.EqualTo((0, (Design)null)));
            designs.Update();
            Assert.That(designs.Designs, Is.EqualTo(new[] { designs.GetDesign(avenue) }));
            Assert.That(designs.GetDesign(junction), Is.Null);
            Assert.Throws<ArgumentException>(() => designs.Add(avenue));
            Assert.Throws<ArgumentException>(() => designs.Add(junction));

            // The same Design stays until something has changed.
            var design = designs.GetDesign(avenue);
            designs.Update();
            Assert.That(designs.GetDesign(avenue), Is.SameAs(design));
            avenue.Shoulder = 1f;
            Assert.That(designs.GetDesign(avenue), Is.SameAs(design));
            designs.Update();
            Assert.That(designs.GetDesign(avenue).Max.Y, Is.EqualTo(design.Max.Y + 1f).Within(1e-4f));

            designs.Remove(avenue);
            designs.Remove(junction);
            designs.Update();
            Assert.That((designs.Designs.Count, designs.GetDesign(avenue)), Is.EqualTo((0, (Design)null)));
            Assert.Throws<ArgumentException>(() => designs.Remove(avenue));
            Assert.Throws<ArgumentException>(() => designs.Remove(junction));

            avenue.Dispose();
            junction.Dispose();
            Assert.Throws<ArgumentException>(() => designs.Add(avenue));
            Assert.Throws<ArgumentException>(() => designs.Add(junction));
            Assert.Throws<ArgumentNullException>(() => designs.Add((Avenue)null));
            Assert.Throws<ArgumentNullException>(() => designs.Add((Junction)null));
            Assert.Throws<ArgumentNullException>(() => designs.Remove((Avenue)null));
            Assert.Throws<ArgumentNullException>(() => designs.Remove((Junction)null));
        }

        // As long as its line is too short, an Avenue is not to be seen.
        [Test]
        public void AnAvenueWaitsForItsLine()
        {
            var line = CreateLine();
            var avenue = new Avenue(line, W, F);
            avenue.Split(avenue.Lanes[0], 30f);
            var designs = new DesignManager();
            designs.Add(avenue);

            foreach (var (length, isThere) in new[] { (Length, true), (20f, false), (40f, true) })
            {
                ((Node)line.To).Position = new Vector2(length, 0f);
                designs.Update();
                Assert.That((designs.GetDesign(avenue) != null, designs.Designs.Count),
                    Is.EqualTo((isThere, isThere ? 1 : 0)));
            }
            Assert.That(designs.GetTiles().GetArea(RoadMaterial.Pavement), Is.EqualTo(40f * W).Within(1e-3f));
        }
    }
}
