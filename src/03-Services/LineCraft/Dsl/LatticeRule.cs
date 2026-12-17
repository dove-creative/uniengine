using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.LineCraft
{
    // Makes the mesh of a SHAPE between two lines, with the Blueprints that fill it. A Rule keeps nothing about the
    // Blueprint, so every one of them gets a Lattice.
    internal class LatticeRule : Rule
    {
        // Internal
        private readonly MeshPlan _plan;
        private readonly IReadOnlyDictionary<FillPlan, Rule> _rules;


        // Content
        public LatticeRule(MeshPlan plan, IReadOnlyDictionary<FillPlan, Rule> rules) => (_plan, _rules) = (plan, rules);

        protected internal override void Build(Blueprint blueprint)
        {
            var lattice = new Lattice(blueprint, _plan, _rules);
            blueprint.OnSettled(lattice.Update);
        }
    }

    // Side 0 is the first line and side 1 the second one. The bars at the points of a side run along the other.
    internal class Lattice
    {
        // Front
        // What every further Blueprint calls its lines.
        public const string Horizontal = "horizontal";
        public const string Vertical = "vertical";

        // Internal
        private readonly Blueprint _blueprint;
        private readonly MeshPlan _plan;
        private readonly IReadOnlyDictionary<FillPlan, Rule> _rules;
        // A bar between two points of the line that it runs along, or without them all along it.
        private readonly ScopeMap<(int Side, Point At, Point From, Point To), Shape> _bars;
        private readonly ScopeMap<(FillPlan Plan, Point Left, Point Right, Point Bottom, Point Top), Blueprint> _fills;
        private readonly IReadOnlyList<Point>[] _points = new IReadOnlyList<Point>[2];


        // Content --------------------
        // Construction
        public Lattice(Blueprint blueprint, MeshPlan plan, IReadOnlyDictionary<FillPlan, Rule> rules)
        {
            (_blueprint, _plan, _rules) = (blueprint, plan, rules);
            _bars = blueprint.KeepEach<(int Side, Point At, Point From, Point To), Shape>(
                key => AddBar(key.Side, key.At, key.From, key.To));
            _fills = blueprint.KeepEach<(FillPlan Plan, Point Left, Point Right, Point Bottom, Point Top), Blueprint>(
                key => AddFill(key.Plan, key.Left, key.Right, key.Bottom, key.Top));
        }

        public void Update()
        {
            for (int side = 0; side < 2; side++) _points[side] = _blueprint.BaseLines[side].Points;
            UpdateBars();
            UpdateFills();
        }

        // Bars --------------------
        private void UpdateBars()
        {
            var runs = new[] { 0, 1 }.SelectMany(side => Enumerable.Range(0, _points[side].Count)
                .SelectMany(at => FindRuns(side, at).Select(run => (Side: side, At: at, run.From, run.To)))).ToArray();
            _bars.Update(runs.Select(GetKey).ToArray());

            foreach (var run in runs)
            {
                // Where a bar is cut, it only touches the one that it ends on.
                var last = GetLast(1 - run.Side);
                var bar = _bars[GetKey(run)];
                bar.StartReach = run.From == 0 ? GetReach(run.Side, run.At, 0, -1f) : 0f;
                bar.EndReach = run.To == last ? GetReach(run.Side, run.At, last, 1f) : 0f;
            }

            (int, Point, Point, Point) GetKey((int Side, int At, int From, int To) run)
            {
                var along = _points[1 - run.Side];
                var isCut = run.From > 0 || run.To < along.Count - 1;

                return (
                    run.Side, _points[run.Side][run.At], isCut ? along[run.From] : null, isCut ? along[run.To] : null);
            }
        }

        // What is left of the bar at a point, in pieces that hang together.
        private IEnumerable<(int From, int To)> FindRuns(int side, int at)
        {
            var from = -1;

            for (int i = 0; i <= GetLast(1 - side); i++)
            {
                var goesOn = HasBar(side, at, i);
                if (goesOn && from < 0) from = i;

                if (!goesOn && from >= 0)
                {
                    yield return (from, i);
                    from = -1;
                }
            }
        }

        // Whether there is a bar at a point of one side, on the way from a point of the other side to the next one.
        private bool HasBar(int side, int at, int index)
        {
            var last = GetLast(1 - side);
            return index < last
                && _plan.HasBarAt(side, new Spot(at, GetLast(side), _points[side][at].IsCorner), index, last);
        }

        private int GetLast(int side) => _points[side].Count - 1;

        private Shape AddBar(int side, Point at, Point from, Point to)
        {
            var along = _blueprint.BaseLines[1 - side];
            var line = from == null ? _blueprint.AddLine(along, at) : _blueprint.AddPart(along, from, to, at);
            var bar = _blueprint.AddShape(line, _plan.Section);
            bar.HasSeamAt = _ => false;

            return bar;
        }

        private float GetReach(int side, int at, int end, float direction)
        {
            var points = new Point[2];
            points[side] = _points[side][at];

            return _blueprint.GetReach(1 - side, points, _points[1 - side][end], direction, _ => _plan.Section);
        }

        // Fills --------------------
        private void UpdateFills()
        {
            var cells = _plan.Fills.Any(fill => !fill.IsWhole) ? FindCells() : null;

            _fills.Update(_plan.Fills.SelectMany(fill =>
                {
                    if (!fill.TryGetRange(0, GetLast(0), out var left, out var right)
                        || !fill.TryGetRange(1, GetLast(1), out var bottom, out var top))
                    {
                        return Enumerable.Empty<(FillPlan, Point, Point, Point, Point)>();
                    }

                    var area = (Left: left, Right: right, Bottom: bottom, Top: top);
                    var areas = fill.IsWhole
                        ? new[] { area }
                        : cells.Where(cell => cell.Left >= left && cell.Right <= right
                            && cell.Bottom >= bottom && cell.Top <= top);

                    return areas.Select(each => (
                        fill, _points[0][each.Left], _points[0][each.Right],
                        _points[1][each.Bottom], _points[1][each.Top]));
                }).ToArray());
        }

        // The areas with bars all around. Two lines cannot describe one that is not a rectangle, so it is left out.
        private List<(int Left, int Right, int Bottom, int Top)> FindCells()
        {
            var cells = new List<(int Left, int Right, int Bottom, int Top)>();
            var (width, height) = (GetLast(0), GetLast(1));
            if (width < 1 || height < 1) return cells;
            var isKnown = new bool[width, height];

            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                {
                    if (isKnown[x, y]) continue;
                    var area = FindArea(x, y);
                    var cell = (Left: area.Min(each => each.X), Right: area.Max(each => each.X) + 1,
                        Bottom: area.Min(each => each.Y), Top: area.Max(each => each.Y) + 1);
                    if (area.Count == (cell.Right - cell.Left) * (cell.Top - cell.Bottom)) cells.Add(cell);
                }

            return cells;

            // Goes on to every neighbor that no bar stands in front of.
            List<(int X, int Y)> FindArea(int startX, int startY)
            {
                var area = new List<(int X, int Y)>();
                Add(startX, startY);

                for (int i = 0; i < area.Count; i++)
                {
                    var (x, y) = area[i];
                    if (!HasBar(0, x, y)) Add(x - 1, y);
                    if (!HasBar(0, x + 1, y)) Add(x + 1, y);
                    if (!HasBar(1, y, x)) Add(x, y - 1);
                    if (!HasBar(1, y + 1, x)) Add(x, y + 1);
                }

                return area;

                void Add(int x, int y)
                {
                    if (isKnown[x, y]) return;
                    isKnown[x, y] = true;
                    area.Add((x, y));
                }
            }
        }

        // The other Rule gets the lower and the left side of the area, as they are seen from the start of both lines.
        private Blueprint AddFill(FillPlan plan, Point left, Point right, Point bottom, Point top)
        {
            var horizontal = _blueprint.AddPart(_blueprint.BaseLines[0], left, right, bottom);
            var vertical = _blueprint.AddPart(_blueprint.BaseLines[1], bottom, top, left);

            return _blueprint.AddChild(_rules[plan], (Horizontal, horizontal), (Vertical, vertical));
        }
    }
}
