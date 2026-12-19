using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniTraffic;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    // The lane tables drawn for UniTraffic: rows from the left, each one cut only where it changes. A row reads as its
    // cells, and a transition cell as its diagonal with the piece on its left and the one on its right: → ← a lane,
    // ▒ a zone, · nothing, ■ before or after a piece where it starts or ends, ↘ ↗ a lane that moves over.
    [TestFixture, Category("UniTraffic")]
    public class RoadTests
    {
        private const float W = 3f;
        private const float Tolerance = 1e-4f;
        private const LaneDirection F = LaneDirection.Forward;
        private const LaneDirection B = LaneDirection.Backward;
        private const LineKind Solid = LineKind.Solid;
        private const LineKind Dashed = LineKind.Dashed;
        private const LineKind Center = LineKind.Center;

        // ← ← ‖ → →, with the baseline on the center line.
        private static Road CreateFourLanes() => new(100f, W, new Pivot(2), B, B, F, F);

        [Test]
        public void LanesLieAroundTheBaseline()
        {
            var road = CreateFourLanes();
            var borders = road.Borders;

            Assert.That(GetTable(road), Is.EqualTo(new[] { "←", "←", "→", "→" }));
            Assert.That(GetOffsets(road, 50f), Is.EqualTo(new[] { -1.5f * W, -0.5f * W, 0.5f * W, 1.5f * W })
                .Within(Tolerance));
            Assert.That(borders.Select(border => border.Kind),
                Is.EqualTo(new[] { Solid, Dashed, Center, Dashed, Solid }));
            Assert.That(borders.Select(border => border.CanCross),
                Is.EqualTo(new[] { false, true, false, true, false }));
            Assert.That(borders.Select(border => border.GetOffset(50f)),
                Is.EqualTo(new[] { -2f * W, -W, 0f, W, 2f * W }).Within(Tolerance));
            Assert.That(borders.All(border => border.From == 0f && border.To == 100f));
            Assert.That(GetStarts(road).All(piece => piece.Next == null && piece.Previous == null));
        }

        [TestCase(0f, 0.5f), TestCase(0.5f, 0f), TestCase(1f, -0.5f)]
        public void TheBaselineCanRunThroughALane(float ratio, float offset)
        {
            var road = new Road(10f, W, new Pivot(0, ratio), F);

            Assert.That(GetStarts(road)[0].GetOffset(5f), Is.EqualTo(offset * W).Within(Tolerance));
        }

        [Test]
        public void ACoveredLaneEndsAndStartsAgainBesideTheZone()
        {
            var road = CreateFourLanes();
            road.Cover(2, 30f, 50f, 5f, Cap.Linear, Cap.Smooth);
            var cells = road.Rows[2].Cells;

            // Only the covered row is cut.
            Assert.That(GetTable(road), Is.EqualTo(new[] { "←", "←", "→ | ╲■▒/→■ | ▒ | ╱▒■/■→ | →", "→" }));
            Assert.That(cells.Select(cell => (cell.From, cell.To)),
                Is.EqualTo(new[] { (0f, 30f), (30f, 35f), (35f, 45f), (45f, 50f), (50f, 100f) }));
            Assert.That(cells.Select(cell => cell.Cap).Where((_, i) => i % 2 == 1),
                Is.EqualTo(new[] { Cap.Linear, Cap.Smooth }));

            // The lane ends against the next one out, and the zone grows from the center line.
            var ending = cells[1].Right;
            AssertSides(ending, 30f, 0f, W);
            AssertSides(ending, 32.5f, 0.5f * W, W);
            AssertSides(ending, 35f, W, W);
            AssertSides(cells[1].Left, 32.5f, 0f, 0.5f * W);
            var starting = cells[3].Right;
            AssertSides(starting, 45f, W, W);
            AssertSides(starting, 46.25f, (1f - 0.15625f) * W, W);
            AssertSides(starting, 50f, 0f, W);

            // Its vehicles go on by changing lanes over a dashed line.
            var borders = GetBorders(road, 32.5f);
            Assert.That(borders.Select(border => border.Kind),
                Is.EqualTo(new[] { Solid, Dashed, Solid, Solid, Dashed, Solid }));
            Assert.That(borders[4].Left, Is.SameAs(ending));
            Assert.That(borders[4].CanCross);
            Assert.That(GetBorders(road, 40f).Select(border => (border.Kind, border.GetOffset(40f))), Is.EqualTo(new[]
            {
                (Solid, -2f * W), (Dashed, -W), (Solid, 0f), (Solid, W), (Solid, 2f * W),
            }));

            Assert.That(Follow(cells[0].Left), Is.EqualTo(new[] { cells[0].Left, ending }));
            Assert.That(Follow(cells[1].Left), Is.EqualTo(new[] { cells[1].Left, cells[2].Left, cells[3].Left }));
            Assert.That(Follow(starting), Is.EqualTo(new[] { starting, cells[4].Left }));
        }

        [Test]
        public void AnInsertedZonePushesTheOuterLanesAway()
        {
            var road = CreateFourLanes();
            road.Insert(2, 30f, 50f, 5f);

            Assert.That(road.Pivot, Is.EqualTo(new Pivot(2)));
            Assert.That(GetTable(road), Is.EqualTo(new[]
            {
                "←", "←", "→ | ╲■▒/↘ | ▒ | ╱▒■/↗ | →", "→ | ╲↘/↘ | → | ╱↗/↗ | →", "· | ╲↘/· | → | ╱↗/· | ·",
            }));
            Assert.That(road.Rows[2].Cells[2].Left.Direction, Is.EqualTo(F));
            Assert.That(GetOffsets(road, 10f),
                Is.EqualTo(new[] { -1.5f, -0.5f, 0.5f, 1.5f }.Select(x => x * W)).Within(Tolerance));
            Assert.That(GetOffsets(road, 40f),
                Is.EqualTo(new[] { -1.5f, -0.5f, 0.5f, 1.5f, 2.5f }.Select(x => x * W)).Within(Tolerance));

            // A lane that moves over is one piece in the triangles of two rows.
            var second = road.Rows[2].Cells[1].Right;
            var third = road.Rows[3].Cells[1].Right;
            Assert.That(road.Rows[3].Cells[1].Left, Is.SameAs(second));
            Assert.That(road.Rows[4].Cells[1].Left, Is.SameAs(third));
            AssertSides(second, 30f, 0f, W);
            AssertSides(second, 35f, W, 2f * W);
            AssertSides(third, 30f, W, 2f * W);
            AssertSides(third, 35f, 2f * W, 3f * W);

            // The lanes leave room for the zone across the diagonals.
            var borders = GetBorders(road, 32.5f);
            Assert.That(borders.Select(border => border.Kind),
                Is.EqualTo(new[] { Solid, Dashed, Solid, Solid, Dashed, Solid }));
            Assert.That(borders[3].Left.Kind, Is.EqualTo(PieceKind.Zone));
            Assert.That(borders[3].Right, Is.SameAs(second));
            Assert.That(Follow(road.Rows[2].Cells[0].Left).Select(GetRows),
                Is.EqualTo(new[] { "2", "2-3", "3", "2-3", "2" }));
        }

        [Test]
        public void AZoneInsertedOnTheLeftPushesLanesToTheLeft()
        {
            var road = CreateFourLanes();
            road.Insert(1, 30f, 50f, 5f);

            Assert.That(road.Pivot, Is.EqualTo(new Pivot(3)));
            Assert.That(GetTable(road), Is.EqualTo(new[]
            {
                "· | ╱·/↗ | ← | ╲·/↘ | ·", "← | ╱↗/■▒ | ▒ | ╲↘/▒■ | ←", "←", "→", "→",
            }));
            Assert.That(road.Rows[1].Cells[2].Left.Direction, Is.EqualTo(B));
            Assert.That(GetOffsets(road, 10f),
                Is.EqualTo(new[] { -1.5f, -0.5f, 0.5f, 1.5f }.Select(x => x * W)).Within(Tolerance));
            Assert.That(GetOffsets(road, 40f),
                Is.EqualTo(new[] { -2.5f, -1.5f, -0.5f, 0.5f, 1.5f }.Select(x => x * W)).Within(Tolerance));
        }

        [Test]
        public void ADroppedOuterLaneEndsAgainstItsNeighbor()
        {
            var road = CreateFourLanes();
            road.Drop(3, 60f, 5f);
            var cells = road.Rows[3].Cells;

            Assert.That(GetTable(road), Is.EqualTo(new[] { "←", "←", "→", "→ | ╱→■/· | ·" }));
            Assert.That(cells.Select(cell => (cell.From, cell.To)),
                Is.EqualTo(new[] { (0f, 60f), (60f, 65f), (65f, 100f) }));
            AssertSides(cells[1].Left, 60f, W, 2f * W);
            AssertSides(cells[1].Left, 65f, W, W);
            Assert.That(GetBorders(road, 80f).Select(border => border.Kind),
                Is.EqualTo(new[] { Solid, Dashed, Center, Solid }));
        }

        [Test]
        public void TheOuterLaneTakesThePlaceOfADroppedInnerLane()
        {
            var road = CreateFourLanes();
            road.Drop(2, 60f, 5f);
            var ending = road.Rows[2].Cells[1].Left;
            var moving = road.Rows[2].Cells[1].Right;

            Assert.That(GetTable(road), Is.EqualTo(new[] { "←", "←", "→ | ╱→■/↗ | →", "→ | ╱↗/· | ·" }));
            Assert.That(road.Rows[3].Cells[1].Left, Is.SameAs(moving));
            Assert.That(Follow(road.Rows[3].Cells[0].Left).Select(GetRows), Is.EqualTo(new[] { "3", "2-3", "2" }));
            AssertSides(ending, 65f, 0f, 0f);
            AssertSides(moving, 60f, W, 2f * W);
            AssertSides(moving, 65f, 0f, W);

            var borders = GetBorders(road, 62.5f);
            Assert.That(borders.Select(border => border.Kind),
                Is.EqualTo(new[] { Solid, Dashed, Center, Dashed, Solid }));
            Assert.That(borders[3].Left, Is.SameAs(ending));
        }

        [Test]
        public void ADropOnTheLeftPullsTheLeftLanesIn()
        {
            var road = CreateFourLanes();
            road.Drop(1, 60f, 5f);

            Assert.That(GetTable(road), Is.EqualTo(new[] { "← | ╲·/↘ | ·", "← | ╲↘/←■ | ←", "→", "→" }));
            Assert.That(road.Pivot, Is.EqualTo(new Pivot(2)));
            AssertSides(road.Rows[1].Cells[1].Right, 65f, 0f, 0f);
            Assert.That(GetOffsets(road, 80f), Is.EqualTo(new[] { -0.5f * W, 0.5f * W, 1.5f * W }).Within(Tolerance));
        }

        [Test]
        public void EditsOfOtherRowsMayOverlap()
        {
            var road = CreateFourLanes();
            road.Cover(2, 30f, 50f, 5f);
            road.Cover(3, 40f, 70f, 5f);
            road.Insert(1, 20f, 60f, 5f);

            // The outer lane has no lane beyond it, so it ends toward the baseline and the zone grows from outside.
            Assert.That(road.Pivot, Is.EqualTo(new Pivot(3)));
            Assert.That(GetTable(road), Is.EqualTo(new[]
            {
                "· | ╱·/↗ | ← | ╲·/↘ | ·",
                "← | ╱↗/■▒ | ▒ | ╲↘/▒■ | ←",
                "←",
                "→ | ╲■▒/→■ | ▒ | ╱▒■/■→ | →",
                "→ | ╱→■/■▒ | ▒ | ╲■→/▒■ | →",
            }));
            AssertSides(road.Rows[3].Cells[1].Right, 32.5f, 0.5f * W, W);
            AssertSides(road.Rows[4].Cells[1].Left, 42.5f, W, 1.5f * W);
            Assert.That(GetOffsets(road, 47.5f), Is.EqualTo(new[] { -2.5f, -1.5f, -0.5f, 0.25f, 0.75f, 1.5f }
                .Select(x => x * W)).Within(Tolerance));
        }

        [Test]
        public void TheEndOfARoadGoesOnIntoTwoRoads()
        {
            var road = CreateFourLanes();
            var left = new Road(40f, W, new Pivot(0, 0.5f), B);
            var right = new Road(40f, W, new Pivot(1), B, F, F);
            var junction = new Junction();
            var ends = GetEnds(road);

            junction.Connect(ends[0], GetStarts(left)[0]);
            for (int i = 1; i < 4; i++) junction.Connect(ends[i], GetStarts(right)[i - 1]);

            Assert.That(junction.Ends, Is.EqualTo(ends));
            Assert.That(ends.Select(piece => piece.Next.Cells[0].Row.Road),
                Is.EqualTo(new[] { left, right, right, right }));
            Assert.That(GetStarts(right).Select(piece => piece.Previous), Is.EqualTo(ends.Skip(1)));
            Assert.That(GetStarts(left)[0].GetOffset(0f), Is.EqualTo(0f).Within(Tolerance));
            Assert.That(GetOffsets(right, 0f), Is.EqualTo(new[] { -0.5f * W, 0.5f * W, 1.5f * W }).Within(Tolerance));
            Assert.That(right.Borders.Select(border => border.Kind),
                Is.EqualTo(new[] { Solid, Center, Dashed, Solid }));

            // Edits carry the ends over to the new last cells, and a dropped lane goes on nowhere.
            road.Cover(3, 60f, 90f, 5f);
            Assert.That(junction.Ends, Is.EqualTo(GetEnds(road)));
            Assert.That(GetStarts(right)[2].Previous, Is.SameAs(road.Rows[3].Cells[4].Left));

            road.Drop(3, 95f, 2f);
            Assert.That(GetStarts(right)[2].Previous, Is.Null);
            Assert.That(junction.Ends.Select(piece => piece.Next),
                Is.EqualTo(new[] { GetStarts(left)[0] }.Concat(GetStarts(right).Take(2))));
        }

        [Test]
        public void OnlyLanesAtRoadEndsConnectTheSameWay()
        {
            var road = CreateFourLanes();
            var other = new Road(10f, W, new Pivot(0), F, B);
            var junction = new Junction();

            Assert.That(() => junction.Connect(GetEnds(road)[2], GetStarts(other)[1]), Throws.ArgumentException);
            Assert.That(() => junction.Connect(null, GetStarts(other)[0]), Throws.ArgumentNullException);

            road.Drop(3, 50f, 5f);
            Assert.That(() => junction.Connect(road.Rows[3].Cells[0].Left, GetStarts(other)[0]),
                Throws.ArgumentException);
            Assert.That(() => junction.Connect(GetEnds(road)[3], GetStarts(other)[0]), Throws.ArgumentException);
            Assert.That(() => junction.Connect(GetEnds(road)[2], road.Rows[3].Cells[1].Left),
                Throws.ArgumentException);

            junction.Connect(GetEnds(road)[2], GetStarts(other)[0]);
            var third = new Road(10f, W, new Pivot(0), F);
            Assert.That(() => junction.Connect(GetEnds(road)[2], GetStarts(other)[0]),
                Throws.InvalidOperationException);
            Assert.That(() => junction.Connect(GetEnds(third)[0], GetStarts(other)[0]),
                Throws.InvalidOperationException);
        }

        [Test]
        public void RoadsNeedALengthLanesAndABaselineInThem()
        {
            Assert.That(() => new Road(0f, W, new Pivot(0), F), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => new Road(10f, float.NaN, new Pivot(0), F),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => new Road(10f, W, new Pivot(0)), Throws.ArgumentException);
            Assert.That(() => new Road(10f, W, new Pivot(1), F), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => new Pivot(-1), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => new Pivot(0, 1.5f), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => new Pivot(0, float.NaN), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void EditsStayInsideCellsWithoutADiagonal()
        {
            var road = CreateFourLanes();
            road.Cover(2, 30f, 50f, 5f);
            var before = Describe(road);

            Assert.That(() => road.Cover(2, 20f, 40f, 2f), Throws.InvalidOperationException);
            Assert.That(() => road.Cover(2, 37f, 43f, 1f), Throws.InvalidOperationException);
            Assert.That(() => road.Insert(2, 20f, 60f, 2f), Throws.InvalidOperationException);
            Assert.That(() => road.Insert(1, 0f, 20f, 2f), Throws.InvalidOperationException);
            Assert.That(() => road.Insert(3, 60f, 100f, 2f), Throws.InvalidOperationException);
            Assert.That(() => road.Cover(1, 60f, 64f, 2f), Throws.ArgumentException);
            Assert.That(() => road.Cover(1, 60f, 80f, 0f), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => road.Cover(4, 60f, 80f, 2f), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => road.Insert(1, 60f, float.PositiveInfinity, 2f),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => road.Drop(2, 40f, 2f), Throws.InvalidOperationException);
            Assert.That(() => road.Drop(1, 98f, 2f), Throws.InvalidOperationException);
            Assert.That(Describe(road), Is.EqualTo(before));

            // Every row that an edit moves has to be one cell over the stretch.
            road.Cover(3, 60f, 80f, 5f);
            before = Describe(road);
            Assert.That(() => road.Insert(2, 55f, 90f, 2f), Throws.InvalidOperationException);
            Assert.That(() => road.Drop(2, 70f, 2f), Throws.InvalidOperationException);
            Assert.That(Describe(road), Is.EqualTo(before));

            road.Drop(3, 90f, 5f);
            Assert.That(() => road.Drop(3, 96f, 2f), Throws.InvalidOperationException);
            Assert.That(() => new Road(10f, W, new Pivot(0, 0.5f), F).Drop(0, 5f, 1f),
                Throws.InvalidOperationException);
        }

        // Content --------------------
        private static string[] GetTable(Road road) =>
            road.Rows.Select(row => string.Join(" | ", row.Cells.Select(GetMarks))).ToArray();

        private static string GetMarks(Cell cell) => cell.Slant switch
        {
            null => GetMark(cell.Left, cell),
            Slant.Right => $"╲{GetMark(cell.Left, cell)}/{GetMark(cell.Right, cell)}",
            _ => $"╱{GetMark(cell.Left, cell)}/{GetMark(cell.Right, cell)}",
        };

        private static string GetMark(Piece piece, Cell cell)
        {
            if (piece.Kind == PieceKind.Empty) return "·";
            if (piece.Cells.Count == 2) return cell.Slant == Slant.Right ? "↘" : "↗";

            var mark = piece.Kind == PieceKind.Zone ? "▒" : piece.Direction == F ? "→" : "←";
            if (cell.Slant == null) return mark;

            return piece.Previous == null ? "■" + mark : piece.Next == null ? mark + "■" : "?";
        }

        // The pieces that are not empty at a place, from the left.
        private static float[] GetOffsets(Road road, float distance)
        {
            var pieces = new List<Piece>();
            foreach (var row in road.Rows)
            {
                var cell = row.Cells.First(cell => cell.From <= distance && distance <= cell.To);
                foreach (var piece in new[] { cell.Left, cell.Right })
                    if (piece.Kind != PieceKind.Empty && !pieces.Contains(piece)) pieces.Add(piece);
            }

            return pieces.Select(piece => piece.GetOffset(distance)).ToArray();
        }

        private static Border[] GetBorders(Road road, float distance) =>
            road.Borders.Where(border => border.From < distance && distance < border.To).ToArray();

        private static Piece[] GetStarts(Road road) => road.Rows.Select(row => row.Cells[0].Left).ToArray();

        private static Piece[] GetEnds(Road road) =>
            road.Rows.Select(row => row.Cells[row.Cells.Count - 1].Right).ToArray();

        private static IEnumerable<Piece> Follow(Piece piece)
        {
            for (; piece != null; piece = piece.Next) yield return piece;
        }

        private static string GetRows(Piece piece) => string.Join("-", piece.Cells.Select(cell => cell.Row.Index));

        private static void AssertSides(Piece piece, float distance, float left, float right)
        {
            var sides = piece.GetSides(distance);
            Assert.That(sides.Left, Is.EqualTo(left).Within(Tolerance), $"Left at {distance}");
            Assert.That(sides.Right, Is.EqualTo(right).Within(Tolerance), $"Right at {distance}");
        }

        private static string Describe(Road road) => $"{road.Pivot} " + string.Join(" / ", road.Rows.Select(row =>
            string.Join(" | ", row.Cells.Select(cell => $"{cell.From}-{cell.To} {GetMarks(cell)}"))));
    }
}
