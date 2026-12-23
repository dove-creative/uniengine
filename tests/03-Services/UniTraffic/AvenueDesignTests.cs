using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    // What an Avenue looks like is compared at many places with what each case says about it.
    [TestFixture, Category("UniTraffic")]
    public class AvenueDesignTests
    {
        // How long a lane closes when nothing is in its way.
        private const float Closing = 3f * W;

        private static Design Draw(Avenue avenue)
        {
            var manager = new DesignManager();
            manager.Add(avenue);
            manager.Update();
            return manager.GetDesign(avenue);
        }

        private static void Check(Avenue avenue, Func<float, Section> expect, float gap = 0.73f)
        {
            var tiles = Draw(avenue).GetTiles();
            CheckSeenFromAbove(tiles);

            for (float along = gap / 2f; along < avenue.Spine.Length; along += gap)
                CheckSection(tiles, expect(along), avenue.Shoulder,
                    side => avenue.Spine.GetPosition((along, side)), $"{along}");
        }

        // Closings --------------------
        // ← ← ‖ → → with an edit, and what lies across the Avenue at each place.
        private static readonly Dictionary<string, (Action<Avenue> Edit, Func<float, Section> Expect)> _cases = new()
        {
            ["None"] = (_ => { }, _ => new Section(-6f, ('B', W), ('B', W), ('F', W), ('F', W))),
            ["OuterEnds"] = (avenue => Cut(avenue, 3, 25f, Length),
                along => new Section(-6f, ('B', W), ('B', W), ('F', W),
                    along < 25f ? ('F', W) : ('f', W * Fade(along, 25f, 25f + Closing)))),
            ["OuterStarts"] = (avenue => Cut(avenue, 3, 0f, 25f),
                along => new Section(-6f, ('B', W), ('B', W), ('F', W),
                    along > 25f ? ('F', W) : ('f', W * Fade(along, 25f, 25f - Closing)))),
            ["OuterLeftEnds"] = (avenue => Cut(avenue, 0, 25f, Length), along =>
            {
                var width = along < 25f ? W : W * Fade(along, 25f, 25f + Closing);
                return new Section(-W - width, (along < 25f ? 'B' : 'b', width), ('B', W), ('F', W), ('F', W));
            }),
            ["OuterCut"] = (avenue => Cut(avenue, 3, 20f, 40f),
                along => new Section(-6f, ('B', W), ('B', W), ('F', W), along is < 20f or > 40f ? ('F', W)
                    : ('f', W * Math.Max(Fade(along, 20f, 20f + Closing), Fade(along, 40f, 40f - Closing))))),
            // Half of the way is left to each of both sides.
            ["OuterCutShort"] = (avenue => Cut(avenue, 3, 20f, 30f),
                along => new Section(-6f, ('B', W), ('B', W), ('F', W), along is < 20f or > 30f
                    ? ('F', W) : ('f', W * Math.Max(Fade(along, 20f, 25f), Fade(along, 30f, 25f))))),
            // It closes to the lane of the same direction, and the hatching lies at the center line.
            ["InnerCut"] = (avenue => Cut(avenue, 2, 20f, 40f), along =>
            {
                if (along is < 20f or > 40f) return new Section(-6f, ('B', W), ('B', W), ('F', W), ('F', W));
                var width = W * Math.Max(Fade(along, 20f, 20f + Closing), Fade(along, 40f, 40f - Closing));
                return new Section(-6f, ('B', W), ('B', W), ('#', W - width), ('f', width), ('F', W));
            }),
            ["InnerEnds"] = (avenue => Cut(avenue, 2, 25f, Length), along =>
            {
                if (along < 25f) return new Section(-6f, ('B', W), ('B', W), ('F', W), ('F', W));
                var width = W * Fade(along, 25f, 25f + Closing);
                return new Section(-6f, ('B', W), ('B', W), ('#', W - width), ('f', width), ('F', W));
            }),
            // Both close together to the side, without a line between them.
            ["TwoEnd"] = (avenue =>
            {
                Cut(avenue, 3, 25f, Length);
                Cut(avenue, 2, 25f, Length);
            }, along =>
            {
                if (along < 25f) return new Section(-6f, ('B', W), ('B', W), ('F', W), ('F', W));
                var width = W * Fade(along, 25f, 25f + Closing);
                return new Section(-6f, ('B', W), ('B', W), ('f', width), ('f', width));
            }),
            // One lane less, and one on the outside instead.
            ["OneMovesOut"] = (avenue =>
            {
                Cut(avenue, 2, 30f, Length);
                avenue.AddLane((30f, 7.5f), (avenue.Spine.Length, 7.5f), W);
            }, along =>
            {
                var (inner, outer) = (W * Fade(along, 30f, 30f + Closing), W * Fade(along, 30f, 30f - Closing));
                return along < 30f
                    ? new Section(-6f, ('B', W), ('B', W), ('F', W), ('F', W), ('f', outer))
                    : new Section(-6f, ('B', W), ('B', W), ('#', W - inner), ('f', inner), ('F', W), ('F', W));
            }),
        };

        // Removes the stretch of a lane between two places.
        private static void Cut(Avenue avenue, int index, float from, float to)
        {
            var lane = avenue.Lanes[index];
            var isForward = avenue.GetDirection(lane) == F;
            foreach (var place in isForward ? new[] { to, from } : new[] { from, to })
            {
                if (place is 0f or Length) continue;
                // Splitting returns what lies farther ahead for the drivers.
                var rest = avenue.Split(lane, place);
                if ((place == from) == isForward) lane = rest;
            }
            avenue.RemoveLane(lane);
        }

        private static readonly string[] _names = _cases.Keys.ToArray();

        [Test]
        public void LanesCloseSmoothly([ValueSource(nameof(_names))] string name, [Values(0f, 0.75f)] float shoulder)
        {
            var avenue = CreateAvenue(B, B, F, F);
            avenue.Shoulder = shoulder;
            _cases[name].Edit(avenue);

            Check(avenue, _cases[name].Expect);
        }

        // The same Avenue seen from its other end.
        [Test]
        public void TheDirectionOfTheSpineMakesNoDifference()
        {
            var (avenue, turned) = (CreateAvenue(B, B, F, F), new Avenue(
                CreateLine(new Vector2(Length, 0f), Vector2.Zero), W, B, B, F, F));
            Cut(avenue, 2, 20f, 40f);
            Cut(turned, 1, 20f, 40f);
            var (tiles, others) = (Draw(avenue).GetTiles(), Draw(turned).GetTiles());

            foreach (var material in Enum.GetValues(typeof(RoadMaterial)).Cast<RoadMaterial>())
                Assert.That(tiles.GetArea(material), Is.EqualTo(others.GetArea(material)).Within(0.02f), $"{material}");
        }

        // Without a lane beside it a lane closes to the place that is the nearest to the Spine.
        [Test]
        public void TheLastLaneClosesAlone()
        {
            var avenue = new Avenue(CreateLine());
            avenue.AddLane((0f, 0.5f), (30f, 0.5f), W);

            Check(avenue, along =>
            {
                if (along < 30f) return new Section(-1f, ('F', W));
                var rate = Fade(along, 30f, 30f + Closing);
                return new Section(-rate, ('f', W * rate));
            });
        }

        // Where no lane is there at all, one closes on the first half of the way and the next one opens on the other.
        [Test]
        public void LanesFarFromEachOtherShareTheWay()
        {
            var avenue = new Avenue(CreateLine());
            avenue.AddLane((0f, 1.5f), (20f, 1.5f), W);
            avenue.AddLane((26f, -4.5f), (Length, -4.5f), W);

            Check(avenue, along =>
            {
                if (along < 23f) return new Section(0f, ('f', W * Fade(along, 20f, 23f)));
                var rate = Fade(along, 26f, 23f);
                return new Section(-3f - W * rate, ('f', W * rate));
            }, 0.31f);
        }

        // A narrow lane is gone a little before the wide hatching beside it.
        [Test]
        public void WhatClosesOutsideOfAHatchingTakesItAlong([Values] bool isLeft)
        {
            var avenue = CreateAvenue(F);
            var side = isLeft ? -8f : 8f;
            avenue.AddLane((0f, side), (30f, side), 1f);

            Check(avenue, along =>
            {
                var rate = Fade(along, 30f, 30f + Closing);
                var (hatch, lane) = (('#', 6f * rate), (along < 30f ? 'F' : 'f', rate));
                return isLeft
                    ? new Section(-1.5f - 7f * rate, lane, hatch, ('F', W))
                    : new Section(-1.5f, ('F', W), hatch, lane);
            });
        }

        // It is done where the Avenue ends.
        [Test]
        public void AClosingIsShorterAtTheEnd()
        {
            var avenue = CreateAvenue(F, F);
            Cut(avenue, 1, 55f, Length);

            Check(avenue, along => new Section(-3f, ('F', W),
                along < 55f ? ('F', W) : ('f', W * Fade(along, 55f, Length))), 0.31f);
        }

        // Hatchings --------------------
        [TestCase(B, F, F)]
        [TestCase(F, B, F)]
        [TestCase(F, F, F)]
        [TestCase(B, F, B)]
        public void WhatNoLaneCoversIsHatched(LaneDirection left, LaneDirection gone, LaneDirection right)
        {
            var avenue = CreateAvenue(left, gone, right);
            avenue.RemoveLane(avenue.Lanes[1]);
            var (one, other) = (left == F ? 'F' : 'B', right == F ? 'F' : 'B');

            Check(avenue, _ => new Section(-4.5f, (one, W), ('#', W), (other, W)));
        }

        // The lane gives way, and the hatching grows between it and the one beside it.
        [Test]
        public void ALaneThatMovesOverLeavesAHatching()
        {
            var avenue = new Avenue(CreateLine());
            avenue.AddLane(F, -1.5f, W);
            var (from, to) = (avenue.Spine.AddNode((20f, 1.5f)), avenue.Spine.AddNode((40f, 4.5f)));
            avenue.AddLane(avenue.Spine.AddNode((0f, 1.5f)), from, W);
            avenue.AddLane(from, to, W);
            avenue.AddLane(to, avenue.Spine.AddNode((Length, 4.5f)), W);

            Check(avenue, along =>
                new Section(-3f, ('F', W), ('#', W * (1f - Fade(along, 20f, 40f))), ('F', W)));
        }

        [Test]
        public void LanesCanHaveDifferentWidths()
        {
            var avenue = new Avenue(CreateLine());
            avenue.AddLane(B, -2f, 4f);
            avenue.AddLane(F, 1.25f, 2.5f);
            avenue.AddLane(F, 4f, W);
            Cut(avenue, 2, 25f, Length);

            // The widest one counts for the length.
            Check(avenue, along => new Section(-4f, ('B', 4f), ('F', 2.5f),
                along < 25f ? ('F', W) : ('f', W * Fade(along, 25f, 25f + 3f * 4f))));
        }

        // A hatching that comes up to the end of the Avenue is closed there.
        [Test]
        public void AHatchingIsClosedAtTheEnd([Values] bool isStart)
        {
            var avenue = CreateAvenue(B, B, F, F);
            Cut(avenue, 1, isStart ? 0f : 30f, isStart ? 30f : Length);
            var tiles = Draw(avenue).GetTiles();

            for (float side = -W + 0.2f; side < -0.2f; side += 0.4f)
                foreach (var (way, isThere) in new[] { (0.07f, true), (0.3f, false) })
                {
                    var found = tiles.Look(avenue.Spine.GetPosition((isStart ? way : Length - way, side)));
                    Assert.That(found.Contains(RoadMaterial.YellowHatch));
                    Assert.That(found.Contains(RoadMaterial.Yellow), Is.EqualTo(isThere), $"{side}, {way}");
                }
        }

        // Curves --------------------
        [Test]
        public void TheDesignFollowsACurve(
            [Values("None", "OuterEnds", "OuterCut", "InnerCut", "OneMovesOut")] string name, [Values] bool isLeft)
        {
            // Its length is only about right, so the end of the lanes is taken from it.
            var line = CreateCurve(Vector2.Zero, new Vector2(30f, 0f), new Vector2(52f, isLeft ? 27f : -27f));
            ((Node)line.To).Position *= 1f + (Length - line.Length) / line.Length;
            var avenue = new Avenue(line, W, B, B, F, F) { Shoulder = 0.5f };
            Assert.That(line.Length, Is.EqualTo(Length).Within(1.5f));
            _cases[name].Edit(avenue);

            Check(avenue, _cases[name].Expect);
        }

        // Patterns --------------------
        // They are the same wherever the ground is divided: the position itself for the pavement, and the place beside
        // the Spine for everything else.
        [Test]
        public void ThePatternComesFromTheSpine()
        {
            var direction = Vector2.Normalize(new Vector2(3f, 4f));
            var from = new Vector2(-20f, 7f);
            var avenue = new Avenue(CreateLine(from, from + direction * Length), W, B, B, F, F) { Shoulder = 1f };
            Cut(avenue, 2, 20f, 40f);
            var design = Draw(avenue);

            foreach (var corner in design.GetTiles().Where(tile => tile.Material == RoadMaterial.Pavement)
                .SelectMany(tile => tile.Corners)) CheckNear(corner.Pattern, corner.Position);
            foreach (var line in design.Lines)
                foreach (var point in line.Path.GetPoints())
                    Assert.That(point.Pattern.Y, Is.EqualTo(GetAlong(point.Position)).Within(1e-3f));
            var hatching = design.Hatchings.Single();
            Assert.That(hatching.Material, Is.EqualTo(RoadMaterial.YellowHatch));
            foreach (var point in hatching.Left.GetPoints().Concat(hatching.Right.GetPoints()))
                CheckNear(point.Pattern, new Vector2(GetSide(point.Position), GetAlong(point.Position)));

            float GetAlong(Vector2 position) => Vector2.Dot(position - from, direction);
            float GetSide(Vector2 position) => Vector2.Dot(position - from, GetRight(direction));
        }

        // All dashes across an Avenue start at the same place along the Spine, though the outer way is longer.
        [Test]
        public void DashesLieBesideEachOtherInACurve()
        {
            var avenue = new Avenue(
                CreateCurve(Vector2.Zero, new Vector2(30f, 0f), new Vector2(30f, 30f)), W, F, F, F, F);
            var lines = Draw(avenue).Lines.Where(line => line.Material == RoadMaterial.WhiteDashed).ToArray();
            Assert.That(lines.Length, Is.EqualTo(3));

            foreach (var (line, side) in lines.Zip(new[] { -W, 0f, W }))
            {
                Assert.That(line.Path.Pattern[^1].Y, Is.EqualTo(avenue.Spine.Length).Within(1e-3f));
                foreach (var point in line.Path.GetPoints())
                    CheckNear(avenue.Spine.GetPosition((point.Pattern.Y, side)), point.Position);
            }
        }

        [Test]
        public void LinesThatGoOnAreOneLine()
        {
            var avenue = CreateAvenue(B, B, F, F);
            avenue.Split(avenue.Lanes[2], 13f);
            avenue.Split(avenue.Lanes[3], 41f);
            var design = Draw(avenue);

            // Two outer ones, the center line and one on each side of it.
            Assert.That(design.Lines.Select(line => line.Material), Is.EquivalentTo(new[]
            {
                RoadMaterial.White, RoadMaterial.White, RoadMaterial.WhiteDashed, RoadMaterial.WhiteDashed,
                RoadMaterial.Yellow,
            }));
            Assert.That((design.Areas.Count, design.Hatchings.Count), Is.EqualTo((1, 0)));
        }
    }
}
