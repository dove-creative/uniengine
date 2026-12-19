using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniTraffic;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class RoadStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomRoadEdits(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[] { "Cover", "Insert", "Drop", "Connect" }, history =>
            {
                var run = new Run(seed);
                run.Verify(history);
            }), seed);

        // However a road got to its state, its table holds together, and the starts and ends of its rows look as the
        // edits say.
        private class Run
        {
            private const float Length = 1000f;
            private const float Width = 3f;
            private const float Tolerance = 1e-3f;
            private const LaneDirection F = LaneDirection.Forward;
            private const LaneDirection B = LaneDirection.Backward;

            private readonly Road _road;
            // Both ends of the road lie at one junction, with another road of one lane for each direction.
            private readonly Junction _junction = new();
            private readonly Arm _start;
            private readonly Arm _end;
            private readonly Arm _other;
            // The directions of the lanes at the start and at the end of each row, and null for something else.
            private readonly List<LaneDirection?> _first;
            private readonly List<LaneDirection?> _last;
            private readonly HashSet<(RoadSide Side, int Row)> _connected = new();
            private Pivot _pivot;
            private Random _random = new(0);


            public Run(int seed)
            {
                // Two ways with the baseline on the center line, one way with it on the left, and one through a lane.
                var (pivot, lanes) = seed switch
                {
                    0 => (new Pivot(2), new[] { B, B, F, F }),
                    1 => (new Pivot(0), new[] { F, F, F }),
                    _ => (new Pivot(1, 0.5f), new[] { B, F, F }),
                };

                (_road, _pivot) = (new Road(Length, Width, pivot, lanes), pivot);
                _first = lanes.Select(lane => (LaneDirection?)lane).ToList();
                _last = _first.ToList();
                _start = _junction.Add(_road, RoadSide.Start, 0f);
                _end = _junction.Add(_road, RoadSide.End, 180f);
                _other = _junction.Add(new Road(10f, Width, new Pivot(1), B, F), RoadSide.End, 90f);
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    switch (history[step])
                    {
                        case "Cover": Cover(); break;
                        case "Insert": Insert(); break;
                        case "Drop": Drop(); break;
                        case "Connect": Connect(); break;
                    }
                }

                Check();
            }

            // Edits --------------------
            private void Cover()
            {
                var (row, from, to, transition) = PickStretch();
                var lane = row >= 0 && row < _road.Rows.Count ? Hold(row, from, to) : null;
                if (lane?.From == 0f && _random.Next(4) == 0) from = 0f;
                if (lane?.To == Length && _random.Next(4) == 0) to = Length;
                var (hasStart, hasEnd) = (from != 0f, to != Length);
                var valid = IsStretch(row, from, to, transition) && lane?.Left.Kind == PieceKind.Lane;
                var (start, end) = (PickCap(), PickCap());
                var ends = valid && LeansRight(row, from, from + transition);
                var starts = valid && LeansRight(row, to - transition, to);
                Edit(valid, () => _road.Cover(row, from, to, transition, start, end));
                if (!valid) return;

                // The lane ends toward the side that the rule says, the zone lies between, and the lane starts again.
                // At an end of the road it is not there any more.
                var cells = _road.Rows[row].Cells.Where(cell => from <= cell.From && cell.To <= to);
                Assert.That(cells.Select(cell => (cell.From, cell.To, cell.Slant, cell.Cap)), Is.EqualTo(new[]
                {
                    (from, from + transition, (Slant?)(ends ? Slant.Right : Slant.Left), start),
                    (hasStart ? from + transition : 0f, hasEnd ? to - transition : Length, null, Cap.Smooth),
                    (to - transition, to, starts ? Slant.Left : Slant.Right, end),
                }.Where((_, i) => i == 1 || (i == 0 ? hasStart : hasEnd))));
                if (!hasStart) Disconnect(RoadSide.Start, _first);
                if (!hasEnd) Disconnect(RoadSide.End, _last);

                void Disconnect(RoadSide side, List<LaneDirection?> lanes)
                {
                    lanes[row] = null;
                    _connected.Remove((side, row));
                }
                Assert.That(Find(row, (from + to) / 2f).Left.Kind, Is.EqualTo(PieceKind.Zone));
            }

            private void Insert()
            {
                var (row, from, to, transition) = PickStretch();
                var valid = IsStretch(row, from, to, transition) && HoldsLane(row, from, to)
                    && (HasOnRight(row) ? Range(row, _road.Rows.Count - 1) : Range(0, row - 1))
                        .All(index => Hold(index, from, to) != null);
                var direction = valid ? Hold(row, from, to).Left.Direction : F;
                Edit(valid, () => _road.Insert(row, from, to, transition, PickCap(), PickCap()));
                if (!valid) return;

                // On either side of the baseline the zone takes the row, and the lane lies on its right.
                var (zone, lane) = (Find(row, (from + to) / 2f), Find(row + 1, (from + to) / 2f));
                Assert.That((zone.From, zone.To), Is.EqualTo((from + transition, to - transition)));
                Assert.That((zone.Left.Kind, zone.Left.Direction), Is.EqualTo((PieceKind.Zone, direction)));
                Assert.That((lane.Slant, lane.Left.Kind, lane.Left.Direction),
                    Is.EqualTo(((Slant?)null, PieceKind.Lane, direction)));

                if (HasOnRight(row))
                {
                    _first.Add(null);
                    _last.Add(null);
                    return;
                }

                _first.Insert(0, null);
                _last.Insert(0, null);
                Shift(RoadSide.Start, _ => true, 1);
                Shift(RoadSide.End, _ => true, 1);
                _pivot = new Pivot(_pivot.Row + 1, _pivot.Ratio);
            }

            private void Drop()
            {
                var row = PickRow();
                var source = _road.Rows[Math.Clamp(row, 0, _road.Rows.Count - 1)];
                var last = source.Cells[source.Cells.Count - 1];
                var length = last.To - last.From;
                var transition = Math.Min(PickTransition(), length / 4f);
                var place = _random.Next(4) > 0
                    ? last.From + length * (float)_random.NextDouble()
                    : (float)_random.NextDouble() * Length;
                var from = PickNear(row, place, transition, last.From + transition, last.To - 2f * transition);

                var valid = row >= 0 && row < _road.Rows.Count && from < from + transition
                    && !(row == _pivot.Row && _pivot.Ratio > 0f && _pivot.Ratio < 1f)
                    && (HasOnRight(row) ? Range(row, _road.Rows.Count - 1) : Range(0, row)).All(index =>
                    {
                        var cell = _road.Rows[index].Cells[_road.Rows[index].Cells.Count - 1];
                        return cell.Slant == null && cell.From < from && from + transition < cell.To;
                    })
                    && last.Left.Kind == PieceKind.Lane;

                Edit(valid, () => _road.Drop(row, from, transition, PickCap()));
                if (!valid) return;

                var right = HasOnRight(row);
                _last.RemoveAt(row);
                _last.Insert(right ? _last.Count : 0, null);
                _connected.Remove((RoadSide.End, row));
                if (right) Shift(RoadSide.End, connected => connected > row, -1);
                else Shift(RoadSide.End, connected => connected < row, 1);
            }

            // Mostly the way that the lane goes there, and sometimes the other one.
            private void Connect()
            {
                var row = _road.Rows[_random.Next(_road.Rows.Count)];
                var side = _random.Next(2) == 0 ? RoadSide.Start : RoadSide.End;
                var piece = row.Cells[side == RoadSide.Start ? 0 : row.Cells.Count - 1].Left;
                var isInbound = side == RoadSide.End == (piece.Direction == F);
                var comesIn = _random.Next(4) > 0 ? isInbound : !isInbound;
                var (from, to) = comesIn ? (piece, _other.Outbound[0]) : (_other.Inbound[0], piece);

                // A lane of one piece goes into the junction at its other end.
                var isWhole = row.Cells.Count == 1;
                if (piece.Kind == PieceKind.Lane && comesIn != isInbound && isWhole)
                    side = side == RoadSide.Start ? RoadSide.End : RoadSide.Start;
                if (piece.Kind == PieceKind.Lane && (comesIn == isInbound || isWhole)
                    && !_connected.Contains((side, row.Index)))
                {
                    var link = _junction.Connect(from, to);
                    Assert.That(comesIn ? link.FromArm : link.ToArm, Is.SameAs(side == RoadSide.End ? _end : _start));
                    _connected.Add((side, row.Index));
                    return;
                }

                var before = Describe();
                Assert.That(() => _junction.Connect(from, to),
                    Throws.InstanceOf<ArgumentException>().Or.InstanceOf<InvalidOperationException>());
                Assert.That(Describe(), Is.EqualTo(before));
            }

            private void Edit(bool valid, Action edit)
            {
                if (valid)
                {
                    edit();
                    return;
                }

                var before = Describe();
                Assert.That(() => edit(),
                    Throws.InstanceOf<ArgumentException>().Or.InstanceOf<InvalidOperationException>());
                Assert.That(Describe(), Is.EqualTo(before));
            }

            // Picks --------------------
            // Mostly a stretch inside a cell without a diagonal, and sometimes anywhere.
            private (int Row, float From, float To, float Transition) PickStretch()
            {
                var row = PickRow();
                var source = _road.Rows[Math.Clamp(row, 0, _road.Rows.Count - 1)];
                var cells = source.Cells.Where(cell => cell.Slant == null).ToList();
                var cell = cells[_random.Next(cells.Count)];
                var length = cell.To - cell.From;
                var transition = Math.Min(PickTransition(), length / 8f);
                if (_random.Next(4) == 0)
                {
                    var anywhere = (float)_random.NextDouble() * Length;
                    return (row, anywhere, anywhere + (float)_random.NextDouble() * 60f, transition);
                }

                var from = PickNear(row, cell.From + length * (0.05f + 0.4f * (float)_random.NextDouble()), transition,
                    cell.From + transition, cell.To - 4f * transition);
                var room = cell.To - from - 2f * transition;
                var to = from + 2f * transition + room * 1.05f * (float)_random.NextDouble();
                return (row, from, to, transition);
            }

            // Half the time, a place near where a cell of another row starts inside the room given, so that the
            // transitions of edits on other rows overlap.
            private float PickNear(int row, float place, float transition, float first, float last)
            {
                if (_random.Next(2) > 0) return place;

                var starts = _road.Rows.Where(other => other.Index != row).SelectMany(other => other.Cells)
                    .Select(cell => cell.From).Where(at => first < at && at < last).ToList();
                return starts.Count == 0
                    ? place
                    : starts[_random.Next(starts.Count)] + transition * (2f * (float)_random.NextDouble() - 1f);
            }

            private float PickTransition() => _random.Next(10) == 0 ? 0f : 1f + 4f * (float)_random.NextDouble();

            // Mostly a row with a lane somewhere, and sometimes any row or one past the sides.
            private int PickRow()
            {
                var lanes = _road.Rows.Where(row => row.Cells.Any(cell => cell.Left.Kind == PieceKind.Lane)).ToList();
                return lanes.Count > 0 && _random.Next(5) > 0
                    ? lanes[_random.Next(lanes.Count)].Index
                    : _random.Next(-1, _road.Rows.Count + 1);
            }

            private Cap PickCap() => _random.Next(2) == 0 ? Cap.Smooth : Cap.Linear;

            // Rules --------------------
            private bool IsStretch(int row, float from, float to, float transition) =>
                row >= 0 && row < _road.Rows.Count && from < from + transition
                && (from == 0f ? 0f : from + transition) < (to == Length ? Length : to - transition)
                && to - transition < to;

            private Cell Hold(int row, float from, float to) => _road.Rows[row].Cells
                .FirstOrDefault(cell => cell.Slant == null && cell.From < from && to < cell.To);

            private bool HoldsLane(int row, float from, float to) => Hold(row, from, to)?.Left.Kind == PieceKind.Lane;

            private bool HasOnRight(int row) => row > _pivot.Row || (row == _pivot.Row && _pivot.Ratio == 0f);

            // A covered lane ends away from the baseline while the row there has a lane all through the transition,
            // and toward it otherwise.
            private bool LeansRight(int row, float from, float to)
            {
                var outward = HasOnRight(row) ? row + 1 : row - 1;
                var away = outward >= 0 && outward < _road.Rows.Count && _road.Rows[outward].Cells.Any(cell =>
                    cell.Slant == null && cell.From <= from && to <= cell.To && cell.Left.Kind == PieceKind.Lane);

                return HasOnRight(row) == away;
            }

            private Cell Find(int row, float distance) =>
                _road.Rows[row].Cells.First(cell => cell.From < distance && distance < cell.To);

            private static IEnumerable<int> Range(int first, int last) =>
                first > last ? Enumerable.Empty<int>() : Enumerable.Range(first, last - first + 1);

            private void Shift(RoadSide side, Func<int, bool> moves, int by)
            {
                var rows = _connected.Where(each => each.Side == side && moves(each.Row)).ToList();
                foreach (var row in rows) _connected.Remove(row);
                foreach (var row in rows) _connected.Add((side, row.Row + by));
            }

            // Checks --------------------
            private void Check()
            {
                var rows = _road.Rows;
                Assert.That(_road.Pivot, Is.EqualTo(_pivot));
                Assert.That(rows.Select(row => GetDirection(row.Cells[0].Left)), Is.EqualTo(_first));
                Assert.That(rows.Select(row => GetDirection(row.Cells[row.Cells.Count - 1].Right)), Is.EqualTo(_last));

                var pieces = new HashSet<Piece>();
                for (int index = 0; index < rows.Count; index++)
                {
                    var row = rows[index];
                    Assert.That(row.Index, Is.EqualTo(index));
                    Assert.That(row.Road, Is.SameAs(_road));
                    Assert.That(row.Cells[0].From, Is.EqualTo(0f));
                    Assert.That(row.Cells[row.Cells.Count - 1].To, Is.EqualTo(Length));

                    for (int i = 0; i < row.Cells.Count; i++)
                    {
                        var cell = row.Cells[i];
                        Assert.That(cell.Row, Is.SameAs(row));
                        Assert.That(cell.To, Is.GreaterThan(cell.From));
                        if (i > 0) Assert.That(cell.From, Is.EqualTo(row.Cells[i - 1].To));

                        // Transition cells never meet, and a row starts and ends without one.
                        Assert.That(cell.Slant == null, Is.EqualTo(cell.Left == cell.Right));
                        if (cell.Slant != null)
                            Assert.That(row.Cells[i - 1].Slant == null && row.Cells[i + 1].Slant == null);

                        Assert.That(cell.Left.Cells, Does.Contain(cell));
                        Assert.That(cell.Right.Cells, Does.Contain(cell));
                        pieces.Add(cell.Left);
                        pieces.Add(cell.Right);
                    }
                }

                foreach (var piece in pieces) CheckPiece(piece);
                CheckPlaces();

                // Each link is where its lane is now.
                Assert.That(_junction.Links.Select(link =>
                {
                    var (arm, lane) = link.FromArm == _other ? (link.ToArm, link.To) : (link.FromArm, link.From);
                    Assert.That(link.FromArm == _other ? arm.Outbound : arm.Inbound, Does.Contain(lane));
                    return (arm.Side, lane.Cells[0].Row.Index);
                }), Is.EquivalentTo(_connected));
            }

            private void CheckPiece(Piece piece)
            {
                var cells = piece.Cells;
                Assert.That(cells.Count, Is.InRange(1, 2));
                if (cells.Count == 2)
                {
                    // A piece that moves over lies in the right triangle of a row and the left one of the next.
                    var (left, right) = (cells[0], cells[1]);
                    Assert.That(right.Row.Index, Is.EqualTo(left.Row.Index + 1));
                    Assert.That(left.Slant, Is.Not.Null);
                    Assert.That(right.Slant, Is.EqualTo(left.Slant));
                    Assert.That((right.From, right.To), Is.EqualTo((left.From, left.To)));
                    Assert.That(left.Right, Is.SameAs(piece));
                    Assert.That(right.Left, Is.SameAs(piece));
                    Assert.That(piece.Kind, Is.Not.EqualTo(PieceKind.Empty));
                    Assert.That(piece.Previous != null && piece.Next != null);
                }

                if (piece.Kind == PieceKind.Empty)
                {
                    Assert.That(piece.Next == null && piece.Previous == null);
                    return;
                }

                if (piece.Next != null)
                {
                    Assert.That(piece.Next.Previous, Is.SameAs(piece));
                    Assert.That(piece.Next.Kind, Is.EqualTo(piece.Kind));
                    Assert.That(piece.Next.Direction, Is.EqualTo(piece.Direction));
                    // It goes on where it ends.
                    Assert.That(piece.Next.Cells[0].Row.Road, Is.SameAs(_road));
                    Assert.That(piece.Next.From, Is.EqualTo(piece.To));
                    AssertSides(piece.Next.GetSides(piece.To), piece.GetSides(piece.To));
                }

                if (piece.Previous != null)
                {
                    Assert.That(piece.Previous.Next, Is.SameAs(piece));
                    Assert.That(piece.Previous.To, Is.EqualTo(piece.From));
                }

                // Pieces start and end only in triangles, where they grow from nothing or shrink to it.
                var cell = cells[0];
                if (cell.Slant == null)
                {
                    if (cell.From > 0f) Assert.That(piece.Previous, Is.Not.Null);
                    if (cell.To < Length) Assert.That(piece.Next, Is.Not.Null);
                }
                else if (cells.Count == 1)
                {
                    var grows = cell.Slant == Slant.Right == (cell.Left == piece);
                    Assert.That(grows
                        ? piece.Previous == null && piece.Next != null
                        : piece.Next == null && piece.Previous != null);

                    var sides = piece.GetSides(grows ? cell.From : cell.To);
                    Assert.That(sides.Right - sides.Left, Is.EqualTo(0f).Within(Tolerance));
                }
            }

            // Between any two places where a cell starts, lanes and zones fill the road side by side without holes,
            // whole rows lie where the pivot says, and a border lies on each side of every piece.
            private void CheckPlaces()
            {
                var places = _road.Rows.SelectMany(row => row.Cells.Select(cell => cell.From)).Append(Length)
                    .Distinct().OrderBy(place => place).ToList();
                var borders = _road.Borders;
                Assert.That(borders.All(border => border.From < border.To));

                for (int i = 1; i < places.Count; i++)
                {
                    var distance = (places[i - 1] + places[i]) / 2f;
                    var pieces = GetPieces(distance);
                    var first = pieces.FindIndex(piece => piece.Kind != PieceKind.Empty);
                    var last = pieces.FindLastIndex(piece => piece.Kind != PieceKind.Empty);
                    var filled = first < 0 ? new List<Piece>() : pieces.GetRange(first, last - first + 1);
                    Assert.That(filled.All(piece => piece.Kind != PieceKind.Empty), $"A hole at {distance}");

                    var sides = filled.Select(piece => piece.GetSides(distance)).ToList();
                    for (int j = 0; j < filled.Count; j++)
                    {
                        Assert.That(sides[j].Right, Is.GreaterThanOrEqualTo(sides[j].Left - Tolerance));
                        if (j > 0) Assert.That(sides[j].Left, Is.EqualTo(sides[j - 1].Right).Within(Tolerance));

                        var cell = filled[j].Cells[0];
                        if (cell.Slant != null) continue;

                        var left = (cell.Row.Index - _pivot.Row - _pivot.Ratio) * Width;
                        AssertSides(sides[j], (left, left + Width));
                    }

                    var expected = filled.Count == 0
                        ? new List<(Piece, Piece)>()
                        : filled.Prepend(null).Zip(filled.Append(null), (left, right) => (left, right)).ToList();
                    var actual = borders.Where(border => border.From < distance && distance < border.To).ToList();
                    Assert.That(actual.Select(border => (border.Left, border.Right)), Is.EqualTo(expected),
                        $"Borders at {distance}");

                    foreach (var border in actual)
                    {
                        var lanes = border.Left?.Kind == PieceKind.Lane && border.Right?.Kind == PieceKind.Lane;
                        var kind = !lanes ? LineKind.Solid
                            : border.Left.Direction == border.Right.Direction ? LineKind.Dashed
                            : LineKind.Center;
                        Assert.That(border.Kind, Is.EqualTo(kind));
                        Assert.That(border.CanCross, Is.EqualTo(kind == LineKind.Dashed));

                        var side = border.Left?.GetSides(distance).Right ?? border.Right.GetSides(distance).Left;
                        Assert.That(border.GetOffset(distance), Is.EqualTo(side).Within(Tolerance));
                    }
                }
            }

            // The pieces at a place, from the left.
            private List<Piece> GetPieces(float distance)
            {
                var pieces = new List<Piece>();
                foreach (var row in _road.Rows)
                {
                    var cell = row.Cells.First(cell => cell.From < distance && distance < cell.To);
                    foreach (var piece in new[] { cell.Left, cell.Right })
                        if (!pieces.Contains(piece)) pieces.Add(piece);
                }

                return pieces;
            }

            private static LaneDirection? GetDirection(Piece piece) =>
                piece.Kind == PieceKind.Lane ? piece.Direction : null;

            private static void AssertSides((float Left, float Right) sides, (float Left, float Right) expected)
            {
                Assert.That(sides.Left, Is.EqualTo(expected.Left).Within(Tolerance));
                Assert.That(sides.Right, Is.EqualTo(expected.Right).Within(Tolerance));
            }

            private string Describe() => $"{_road.Pivot} {_junction.Links.Count} " + string.Join(" / ",
                _road.Rows.Select(row => string.Join(",", row.Cells.Select(cell =>
                    $"{cell.From}-{cell.To}{cell.Slant}{cell.Cap}{Describe(cell.Left)}{Describe(cell.Right)}"))));

            private static string Describe(Piece piece) =>
                $"{piece.Kind}{piece.Direction}{piece.Cells.Count}{piece.Next != null}{piece.Previous != null}";
        }
    }
}
