using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A road as a table of lanes: rows across the baseline, each one cut into cells along the road only where it
    /// changes. An edit changes the rows that it reaches over a stretch, and puts transition cells at its ends.
    /// </summary>
    public class Road
    {
        // Front
        /// <summary>
        /// From the left.
        /// </summary>
        public IReadOnlyList<Row> Rows => _rows;
        /// <summary>
        /// Where the baseline runs through the rows. All places across the road are measured from it.
        /// </summary>
        public Pivot Pivot { get; private set; }
        public float Length { get; }
        /// <summary>
        /// The width of every row.
        /// </summary>
        public float LaneWidth { get; }
        /// <summary>
        /// How far the pavement goes on outside of the outer lines, on both sides. It is 0 unless it is set.
        /// </summary>
        public float Shoulder
        {
            get => _shoulder;
            set => _shoulder = value >= 0f && !float.IsInfinity(value)
                ? value
                : throw new ArgumentOutOfRangeException(nameof(value), value, "A shoulder is not narrower than 0.");
        }
        /// <summary>
        /// The lines beside the pieces that are not empty, from the left: along the side of each row, cut wherever a
        /// cell on either side of it ends, and after each side the diagonals of its row. They are made again on each
        /// call.
        /// </summary>
        public IReadOnlyList<Border> Borders
        {
            get
            {
                var borders = new List<Border>();
                for (int line = 0; line <= _rows.Count; line++)
                {
                    AddAlong(borders, line);
                    if (line == _rows.Count) break;

                    foreach (var cell in _rows[line].Cells)
                        if (cell.Slant != null) Add(borders, cell.Left, cell.Right, cell.From, cell.To, cell.Cap);
                }

                return borders;
            }
        }

        // Internal
        private readonly List<Row> _rows = new();
        private float _shoulder;


        // Content --------------------
        // Construction
        /// <summary>
        /// Makes a road with a lane in each row, from the left, and each row in one cell.
        /// </summary>
        public Road(float length, float laneWidth, Pivot pivot, params LaneDirection[] lanes)
        {
            if (!(length > 0f) || float.IsInfinity(length))
                throw new ArgumentOutOfRangeException(nameof(length), length, "A road is longer than 0.");
            if (!(laneWidth > 0f) || float.IsInfinity(laneWidth))
                throw new ArgumentOutOfRangeException(nameof(laneWidth), laneWidth, "A lane is wider than 0.");
            if (lanes == null || lanes.Length == 0) throw new ArgumentException("A road has a lane.", nameof(lanes));
            if (pivot.Row >= lanes.Length)
                throw new ArgumentOutOfRangeException(nameof(pivot), pivot, "The baseline runs through a row.");

            (Length, LaneWidth, Pivot) = (length, laneWidth, pivot);
            foreach (var direction in lanes)
            {
                var row = new Row(this) { Index = _rows.Count };
                _rows.Add(row);
                Place(row, 0f, length, new Piece(PieceKind.Lane, direction));
            }
        }

        // Edit
        /// <summary>
        /// Covers the lane in a row with a zone from <paramref name="from"/> to <paramref name="to"/>. The lane ends in
        /// a transition cell at the start of the stretch and starts again in one at its end, and the road keeps its
        /// width. It ends away from the baseline while the row there has a lane all through the transition, and
        /// toward it otherwise, and starts again in the same way. A stretch from 0 or to the length of the road has no
        /// transition there, and the lane is not there at that end.
        /// </summary>
        public void Cover(int row, float from, float to, float transition, Cap start = Cap.Smooth, Cap end = Cap.Smooth)
        {
            var (hasStart, hasEnd) = (from != 0f, to != Length);
            CheckStretch(row, from, to, transition, hasStart, hasEnd);
            var cell = Find(row, from, to, hasStart, hasEnd);
            var lane = cell.Left;
            if (lane.Kind != PieceKind.Lane) throw new InvalidOperationException("No lane is there.");

            var ends = LeansRight(row, from, from + transition);
            var starts = LeansRight(row, to - transition, to);
            var zone = new Piece(PieceKind.Zone, lane.Direction);
            var (last, rest) = (cell.To, Cut(cell, from));
            if (!hasStart)
            {
                _rows[row].Remove(cell);
                lane.RemoveLinks(RoadSide.Start);
            }
            if (!hasEnd) rest.RemoveLinks(RoadSide.End);
            Place(_rows[row], hasStart ? from + transition : from, hasEnd ? to - transition : to, zone);
            if (hasEnd) Place(_rows[row], to, last, rest);

            // A lane that ends toward the right side of its row is the right piece of a diagonal from the left side to
            // the right one, and one that starts there is the right piece of a diagonal the other way.
            if (hasStart)
                Join(
                    row, from, from + transition, ends ? Slant.Right : Slant.Left, start,
                    new[] { lane }, new[] { zone });
            if (hasEnd)
                Join(row, to - transition, to, starts ? Slant.Left : Slant.Right, end, new[] { zone }, new[] { rest });
        }

        /// <summary>
        /// Puts a zone as wide as a lane on the left of the lane in a row, from <paramref name="from"/> to
        /// <paramref name="to"/>. The rows on the far side of it from the baseline move away in transition cells at
        /// the start of the stretch and come back in ones at its end, and the road gets a row at that side for them.
        /// The other rows stay as they are.
        /// </summary>
        public void Insert(
            int row, float from, float to, float transition, Cap start = Cap.Smooth, Cap end = Cap.Smooth)
        {
            CheckStretch(row, from, to, transition);
            var lane = Find(row, from, to).Left;
            if (lane.Kind != PieceKind.Lane) throw new InvalidOperationException("No lane is there.");

            // On the right the lane moves away with the rows beyond it, and on the left the zone comes between the
            // lane and the rows that move.
            var right = Pivot.HasOnRight(row);
            var (first, last) = right ? (row, _rows.Count - 1) : (0, row - 1);
            var cells = Enumerable.Range(first, last - first + 1).Select(index => Find(index, from, to)).ToList();

            var added = new Row(this);
            _rows.Insert(right ? _rows.Count : 0, added);
            Renumber();
            Place(added, 0f, Length, Piece.CreateEmpty());
            if (right) cells.Add(added.Cells[0]);
            else
            {
                cells.Insert(0, added.Cells[0]);
                Pivot = new Pivot(Pivot.Row + 1, Pivot.Ratio);
            }

            first = right ? row : 0;
            var count = cells.Count;
            var ends = cells.Select(cell => cell.To).ToArray();
            var before = cells.Select(cell => cell.Left).ToArray();
            var after = cells.Select(cell => Cut(cell, from)).ToArray();
            var middle = new Piece[count];
            var zone = new Piece(PieceKind.Zone, lane.Direction);
            for (int i = 0; i < count; i++)
                middle[i] = right
                    ? i == 0 ? zone : before[i - 1].Copy()
                    : i == count - 1 ? zone : before[i + 1].Copy();

            for (int i = 0; i < count; i++)
            {
                Place(_rows[first + i], from + transition, to - transition, middle[i]);
                Place(_rows[first + i], to, ends[i], after[i]);
            }

            var away = right ? Slant.Right : Slant.Left;
            var back = right ? Slant.Left : Slant.Right;
            Join(first, from, from + transition, away, start, before, middle);
            Join(first, to - transition, to, back, end, middle, after);
        }

        /// <summary>
        /// Takes the lane in a row off the road from <paramref name="from"/> to its end. The lane ends in a transition
        /// cell there, and the rows on the far side of it from the baseline move over into its place. The outermost
        /// row there is empty after that.
        /// </summary>
        public void Drop(int row, float from, float transition, Cap cap = Cap.Smooth)
        {
            CheckRow(row);
            CheckTransition(from, transition);
            if (Pivot.RunsThrough(row)) throw new InvalidOperationException("The baseline runs through the lane.");

            var right = Pivot.HasOnRight(row);
            var (first, last) = right ? (row, _rows.Count - 1) : (0, row);
            var cells = GetEnd(RoadSide.End).Skip(first).Take(last - first + 1).ToArray();
            if (cells.Any(cell => cell.Slant != null || !(cell.From < from && from + transition < cell.To)))
                throw new InvalidOperationException(
                    "A drop lies inside the last cells of the rows that move, clear of their ends.");
            if (cells[row - first].Left.Kind != PieceKind.Lane)
                throw new InvalidOperationException("No lane is there.");

            var count = cells.Length;
            var before = cells.Select(cell => cell.Left).ToArray();
            var rests = cells.Select(cell => Cut(cell, from)).ToArray();

            // The dropped lane goes on nowhere, and every row beyond it takes what the next one out had.
            rests[row - first].RemoveLinks(RoadSide.End);

            var after = new Piece[count];
            for (int i = 0; i < count; i++)
            {
                var source = right ? i + 1 : i - 1;
                after[i] = source >= 0 && source < count ? rests[source] : Piece.CreateEmpty();
                Place(_rows[first + i], from + transition, Length, after[i]);
            }

            Join(first, from, from + transition, right ? Slant.Left : Slant.Right, cap, before, after);
        }

        // Checks --------------------
        private void CheckStretch(
            int row, float from, float to, float transition, bool hasStart = true, bool hasEnd = true)
        {
            CheckRow(row);
            CheckTransition(from, transition);
            if (!float.IsFinite(to)) throw new ArgumentOutOfRangeException(nameof(to), to, "A place is finite.");
            if (!((hasStart ? from + transition : from) < (hasEnd ? to - transition : to) && to - transition < to))
                throw new ArgumentException("A stretch is longer than its transitions.", nameof(to));
        }

        private void CheckRow(int row)
        {
            if (row < 0 || row >= _rows.Count)
                throw new ArgumentOutOfRangeException(nameof(row), row, "The road has no such row.");
        }

        private static void CheckTransition(float from, float transition)
        {
            if (!float.IsFinite(from)) throw new ArgumentOutOfRangeException(nameof(from), from, "A place is finite.");
            if (!(from + transition > from) || float.IsInfinity(transition))
                throw new ArgumentOutOfRangeException(nameof(transition), transition, "A transition is longer than 0.");
        }

        // The cell of a row without a diagonal that holds a stretch clear of its ends, or up to an end of the road
        // where the stretch has no transition.
        private Cell Find(int row, float from, float to, bool hasStart = true, bool hasEnd = true) =>
            _rows[row].Find(from, to, hasStart, hasEnd)
            ?? throw new InvalidOperationException(
                "A stretch lies inside a cell without a diagonal, clear of its ends.");

        // Whether a covered lane ends toward the right side of its row over a transition, or starts from it: away
        // from the baseline while the row there has a lane all through the transition, and toward the baseline
        // otherwise.
        private bool LeansRight(int row, float from, float to)
        {
            var right = Pivot.HasOnRight(row);
            var outward = right ? row + 1 : row - 1;
            var hasLane = outward >= 0 && outward < _rows.Count && _rows[outward].Cells.Any(cell =>
                cell.Slant == null && cell.From <= from && to <= cell.To && cell.Left.Kind == PieceKind.Lane);

            return right == hasLane;
        }

        // Table --------------------
        private void Renumber()
        {
            for (int i = 0; i < _rows.Count; i++) _rows[i].Index = i;
        }

        private static void Place(Row row, float from, float to, Piece piece)
        {
            var cell = new Cell(row, from, to);
            row.Add(cell);
            cell.Fill(piece);
        }

        // Ends a cell without a diagonal at a place, and returns a copy of its piece for what comes after it. The copy
        // takes over where the piece went on, in the road or at a junction at the end of it.
        private static Piece Cut(Cell cell, float at)
        {
            var piece = cell.Left;
            var rest = piece.Copy();
            if (piece.Next != null)
            {
                Piece.Link(rest, piece.Next);
                piece.Next = null;
            }

            piece.GiveLinks(rest);
            cell.To = at;
            return rest;
        }

        // Puts a transition cell from one place to another in each row of a run, from the first one on. Each row has
        // one of the given pieces before the transition and one after it. Across the diagonals the rows move one row
        // over to the side that the diagonals run to: a piece goes on into the piece after the transition there when
        // they are alike, and ends otherwise. A piece after the transition that nothing goes on into starts in it.
        private void Join(int first, float from, float to, Slant slant, Cap cap, Piece[] before, Piece[] after)
        {
            var count = before.Length;
            var shift = slant == Slant.Right ? 1 : -1;
            var cells = new Cell[count];
            for (int i = 0; i < count; i++)
            {
                cells[i] = new Cell(_rows[first + i], from, to, slant, cap);
                _rows[first + i].Add(cells[i]);
            }

            // The piece that leaves each row across its diagonal, and the one that comes into it.
            var leaving = new Piece[count];
            var coming = new Piece[count];
            for (int i = 0; i < count; i++)
            {
                var target = i + shift;
                if (target < 0 || target >= count || !GoesOn(before[i], after[target]))
                {
                    leaving[i] = before[i].Copy();
                    if (before[i].Kind != PieceKind.Empty) Piece.Link(before[i], leaving[i]);
                    continue;
                }

                var moving = before[i].Copy();
                Piece.Link(before[i], moving);
                Piece.Link(moving, after[target]);
                leaving[i] = coming[target] = moving;
            }

            for (int i = 0; i < count; i++)
            {
                if (coming[i] == null)
                {
                    coming[i] = after[i].Copy();
                    if (after[i].Kind != PieceKind.Empty) Piece.Link(coming[i], after[i]);
                }

                // Across ╲ the left piece grows and the right one shrinks, and across ╱ the other way round.
                if (slant == Slant.Right) cells[i].Fill(coming[i], leaving[i]);
                else cells[i].Fill(leaving[i], coming[i]);
            }
        }

        private static bool GoesOn(Piece piece, Piece next) =>
            piece.Kind != PieceKind.Empty && next.Kind == piece.Kind && next.Direction == piece.Direction;

        // Borders --------------------
        // Along the line on the left of a row, or on the right of the last one, cut wherever a cell on either side
        // of it ends.
        private void AddAlong(List<Border> borders, int line)
        {
            var left = line > 0 ? _rows[line - 1].Cells : null;
            var right = line < _rows.Count ? _rows[line].Cells : null;
            var (i, j, from) = (0, 0, 0f);
            while (from < Length)
            {
                var (upper, lower) = (left?[i], right?[j]);
                var to = Math.Min(upper?.To ?? Length, lower?.To ?? Length);
                Add(borders, upper?.Right, lower?.Left, from, to, Cap.Linear);

                if (upper != null && upper.To <= to) i++;
                if (lower != null && lower.To <= to) j++;
                from = to;
            }
        }

        private static void Add(List<Border> borders, Piece left, Piece right, float from, float to, Cap cap)
        {
            if (left?.Kind == PieceKind.Empty) left = null;
            if (right?.Kind == PieceKind.Empty) right = null;

            // Nothing on either side, or one piece that moves over the line.
            if (left != right) borders.Add(new Border(left, right, from, to, cap));
        }

        // Geometry --------------------
        // Where the line on the left of a row lies, from the baseline to the right. The rows all have the width of a
        // lane, and empty pieces lie only at the outsides.
        internal float GetLine(int index) => (index - Pivot.Row - Pivot.Ratio) * LaneWidth;

        // The line that lies at an offset, or nearest to it.
        internal int FindLine(float offset) => (int)MathF.Round(offset / LaneWidth + Pivot.Row + Pivot.Ratio);

        internal float GetMiddle(int row) => (GetLine(row) + GetLine(row + 1)) / 2f;

        // The cells at an end of the road, from the left. None of them has a diagonal.
        internal IEnumerable<Cell> GetEnd(RoadSide side) =>
            _rows.Select(row => row.Cells[side == RoadSide.Start ? 0 : row.Cells.Count - 1]);
    }
}
