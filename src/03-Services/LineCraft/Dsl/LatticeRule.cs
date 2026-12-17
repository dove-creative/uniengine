using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.LineCraft
{
    // Makes the mesh of a SHAPE between two or three lines, with the Blueprints that fill it. A Rule keeps nothing about
    // the Blueprint, so every one of them gets a Lattice.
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

    // Every line is a side. All bars and fills are on faces, where the bars at the points of one side run along the other.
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
        private readonly LatticeFace[] _allFaces;
        // A bar between two points of the line that it runs along, or without them all along it. On is the point at which a
        // box has the face.
        private readonly ScopeMap<(int Along, Point At, Point On, Point From, Point To), Shape> _bars;
        private readonly ScopeMap<
            (FillPlan Plan, Point On, Point Left, Point Right, Point Bottom, Point Top), Blueprint> _fills;
        private readonly IReadOnlyList<Point>[] _points;
        private LatticeFace[] _faces;


        // Content --------------------
        // Construction
        public Lattice(Blueprint blueprint, MeshPlan plan, IReadOnlyDictionary<FillPlan, Rule> rules)
        {
            (_blueprint, _plan, _rules) = (blueprint, plan, rules);
            _allFaces = LatticeFace.GetAll(plan.Lines.Count).ToArray();
            _points = new IReadOnlyList<Point>[plan.Lines.Count];
            _bars = blueprint.KeepEach<(int Along, Point At, Point On, Point From, Point To), Shape>(
                key => AddBar(key.Along, key.At, key.On, key.From, key.To));
            _fills = blueprint.KeepEach<
                (FillPlan Plan, Point On, Point Left, Point Right, Point Bottom, Point Top), Blueprint>(
                key => AddFill(key.Plan, key.On, key.Left, key.Right, key.Bottom, key.Top));
        }

        public void Update()
        {
            for (int side = 0; side < _points.Length; side++) _points[side] = _blueprint.BaseLines[side].Points;
            // Nothing lies between lines that have no length.
            _faces = _points.All(points => points.Count > 1) ? _allFaces : Array.Empty<LatticeFace>();
            UpdateBars();
            UpdateFills();
        }

        // Bars --------------------
        private void UpdateBars()
        {
            var runs = _faces.SelectMany(face => new[] { face.Across, face.Up }
                .SelectMany(side => Enumerable.Range(0, _points[side].Count)
                    .Where(at => !IsOnOtherFace(face, side, at))
                    .SelectMany(at => FindRuns(face, side, at)
                        .Select(run => (Face: face, Side: side, At: at, run.From, run.To))))).ToArray();
            _bars.Update(runs.Select(GetKey).ToArray());

            foreach (var run in runs)
            {
                // Where a bar is cut, it only touches the one that it ends on.
                var last = GetLast(run.Face.GetOther(run.Side));
                var bar = _bars[GetKey(run)];
                bar.StartReach = run.From == 0 ? GetReach(run.Face, run.Side, run.At, false) : 0f;
                bar.EndReach = run.To == last ? GetReach(run.Face, run.Side, run.At, true) : 0f;
            }

            (int, Point, Point, Point, Point) GetKey((LatticeFace Face, int Side, int At, int From, int To) run)
            {
                var along = run.Face.GetOther(run.Side);
                var points = _points[along];
                var isCut = run.From > 0 || run.To < GetLast(along);

                return (
                    along, _points[run.Side][run.At], FindPlace(run.Face),
                    isCut ? points[run.From] : null, isCut ? points[run.To] : null);
            }
        }

        // Two faces of a box share the bar on their edge. Only one of them makes it.
        private bool IsOnOtherFace(LatticeFace face, int side, int at) =>
            side < face.Side && (at == 0 || at == GetLast(side));

        // What is left of the bar at a point, in pieces that hang together.
        private IEnumerable<(int From, int To)> FindRuns(LatticeFace face, int side, int at)
        {
            var from = -1;

            for (int i = 0; i <= GetLast(face.GetOther(side)); i++)
            {
                var goesOn = HasBar(face, side, at, i);
                if (goesOn && from < 0) from = i;

                if (!goesOn && from >= 0)
                {
                    yield return (from, i);
                    from = -1;
                }
            }
        }

        // Whether there is a bar at a point of one side, on the way from a point of the other side to the next one.
        private bool HasBar(LatticeFace face, int side, int at, int index)
        {
            var last = GetLast(face.GetOther(side));
            return index < last
                && _plan.HasBarAt(face, side, new Spot(at, GetLast(side), _points[side][at].IsCorner), index, last);
        }

        private int GetLast(int side) => _points[side].Count - 1;

        // The point at which a box has the face, or nothing between two lines.
        private Point FindPlace(LatticeFace face) =>
            face.Side < 0 ? null : _points[face.Side][face.IsLast ? GetLast(face.Side) : 0];

        private Shape AddBar(int along, Point at, Point on, Point from, Point to)
        {
            var line = AddLine(_blueprint.BaseLines[along], from, to, at, on);
            var bar = _blueprint.AddShape(line, _plan.Section);
            bar.HasSeamAt = _ => false;

            return bar;
        }

        private Line AddLine(Line parent, Point from, Point to, Point at, Point on)
        {
            var through = on == null ? new[] { at } : new[] { at, on };

            return from == null ? _blueprint.AddLine(parent, through) : _blueprint.AddPart(parent, from, to, through);
        }

        private float GetReach(LatticeFace face, int side, int at, bool isLast)
        {
            var along = face.GetOther(side);
            var points = new Point[_points.Length];
            points[side] = _points[side][at];
            if (face.Side >= 0) points[face.Side] = FindPlace(face);

            return _blueprint.GetReach(
                along, points, _points[along][isLast ? GetLast(along) : 0], isLast ? 1f : -1f,
                other => other != face.Side || GoesOnBehind() ? _plan.Section : null);

            // On a box, the bar can go on around the edge, unless that part is dropped.
            bool GoesOnBehind()
            {
                var behind = _faces.First(each => each.Side == along && each.IsLast == isLast);
                return HasBar(behind, side, at, face.IsLast ? GetLast(face.Side) - 1 : 0);
            }
        }

        // Fills --------------------
        private void UpdateFills()
        {
            _fills.Update(_faces.SelectMany(face =>
            {
                var fills = _plan.Fills.Where(fill => fill.IsOn(face)).ToArray();
                var cells = fills.Any(fill => !fill.IsWhole) ? FindCells(face) : null;
                var (on, across, up) = (FindPlace(face), _points[face.Across], _points[face.Up]);

                return fills.SelectMany(fill => FindAreas(fill, face, cells).Select(area => (
                    fill, on, across[area.Left], across[area.Right], up[area.Bottom], up[area.Top])));
            }).ToArray());
        }

        private IEnumerable<(int Left, int Right, int Bottom, int Top)> FindAreas(
            FillPlan fill, LatticeFace face, List<(int Left, int Right, int Bottom, int Top)> cells)
        {
            if (!fill.TryGetRange(face.Across, GetLast(face.Across), out var left, out var right)
                || !fill.TryGetRange(face.Up, GetLast(face.Up), out var bottom, out var top))
            {
                return Enumerable.Empty<(int, int, int, int)>();
            }

            return fill.IsWhole
                ? new[] { (left, right, bottom, top) }
                : cells.Where(cell => cell.Left >= left && cell.Right <= right
                    && cell.Bottom >= bottom && cell.Top <= top);
        }

        // The areas with bars all around. Two lines cannot describe one that is not a rectangle, so it is left out.
        private List<(int Left, int Right, int Bottom, int Top)> FindCells(LatticeFace face)
        {
            var cells = new List<(int Left, int Right, int Bottom, int Top)>();
            var (width, height) = (GetLast(face.Across), GetLast(face.Up));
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
                    if (!HasBar(face, face.Across, x, y)) Add(x - 1, y);
                    if (!HasBar(face, face.Across, x + 1, y)) Add(x + 1, y);
                    if (!HasBar(face, face.Up, y, x)) Add(x, y - 1);
                    if (!HasBar(face, face.Up, y + 1, x)) Add(x, y + 1);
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
        private Blueprint AddFill(FillPlan plan, Point on, Point left, Point right, Point bottom, Point top)
        {
            var horizontal = AddLine(left.Line, left, right, bottom, on);
            var vertical = AddLine(bottom.Line, bottom, top, left, on);

            return _blueprint.AddChild(_rules[plan], (Horizontal, horizontal), (Vertical, vertical));
        }
    }
}
