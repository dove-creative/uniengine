using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.LineCraft
{
    // What the text calls a line. The Blueprint finds it when the Rule is used.
    internal class LineName
    {
        // Front
        public SentenceToken Token { get; }
        // Nothing for the only line.
        public string Name { get; }


        // Content
        public LineName(SentenceToken token, string name) => (Token, Name) = (token, name);

        public Line FindIn(Blueprint blueprint)
        {
            if (Name != null) return blueprint.FindBaseLine(Name) ?? throw Token.Fail($"There is no line '{Name}'.");

            return blueprint.BaseLines.Count == 1
                ? blueprint.BaseLines[0]
                : throw Token.Fail("There are several lines. Choose one by its name: baselines['name'].");
        }

        public override string ToString() => Name == null ? "baseline" : $"baselines['{Name}']";
    }

    // What the text calls the Rule of a further Blueprint.
    internal class RuleName
    {
        public SentenceToken Token { get; }
        public string Name { get; }

        public RuleName(SentenceToken token, string name) => (Token, Name) = (token, name);
    }

    // Everything that the text says about the mesh of one SHAPE. It has one line, or two or three that span a lattice. Each
    // of those is a side, and on a face the bars at the points of one side run along the other one.
    internal class MeshPlan
    {
        // Front
        public Section Section { get; }
        public IReadOnlyList<LineName> Lines { get; }
        public List<Division> Divisions { get; } = new();
        public List<PropPlan> Props { get; } = new();
        public List<FillPlan> Fills { get; } = new();

        // Property
        public bool IsLattice => Lines.Count > 1;
        public bool IsBox => Lines.Count == 3;


        // Content
        public MeshPlan(Section section, IReadOnlyList<LineName> lines) => (Section, Lines) = (section, lines);

        // Returns -1 for a line that the mesh is not made from.
        public int FindSide(LineName line)
        {
            for (int i = 0; i < Lines.Count; i++)
                if (Lines[i].Name == line.Name) return i;
            return -1;
        }

        // Whether the mesh along a single line has edges at a point.
        public bool HasSeamAt(Spot spot) => spot.IsStop || Divisions.Any(division => division.IsAt(0, spot));

        // Whether a face has a bar at a point of one side, on the way from a point of the other side to the next one.
        public bool HasBarAt(LatticeFace face, int side, Spot spot, int index, int last) =>
            spot.IsStop
            || Divisions.Any(each => each.IsAt(side, spot) && !each.IsDroppedAt(face, side, spot, index, last));
    }

    // What one DIVIDE says.
    internal class Division
    {
        // Internal
        private readonly IReadOnlyList<int> _sides;
        private readonly IReadOnlyList<Condition> _chosen;
        private readonly IReadOnlyList<(int Side, Condition Condition)> _dropped;


        // Content
        public Division(
            IReadOnlyList<int> sides,
            IReadOnlyList<Condition> chosen,
            IReadOnlyList<(int Side, Condition Condition)> dropped) =>
            (_sides, _chosen, _dropped) = (sides, chosen, dropped);

        public bool IsAt(int side, Spot spot) =>
            _sides.Contains(side) && _chosen.All(condition => condition.Holds(spot));

        public bool IsDroppedAt(LatticeFace face, int side, Spot spot, int index, int last) =>
            _dropped.Count > 0
            && _dropped.All(each => each.Side == side ? each.Condition.Holds(spot)
                : each.Side == face.Side ? each.Condition.HoldsForFace(face.IsLast)
                : each.Condition.HoldsBehind(index, last));
    }

    // What one PLACE says.
    internal class PropPlan
    {
        // Front
        public string ModelPath { get; }
        public Vector2 At { get; }

        // Internal
        private readonly IReadOnlyList<Condition> _chosen;


        // Content
        public PropPlan(string modelPath, Vector2 at, IReadOnlyList<Condition> chosen) =>
            (ModelPath, At, _chosen) = (modelPath, at, chosen);

        public bool IsAt(Spot spot) => _chosen.All(condition => condition.Holds(spot));
    }

    // What one FILL says.
    internal class FillPlan
    {
        // Front
        public RuleName Rule { get; }
        // Whether one Blueprint fills everything on a face, instead of one for each cell.
        public bool IsWhole { get; }

        // Internal
        private readonly IReadOnlyList<(int Side, Condition Condition)> _chosen;


        // Content
        public FillPlan(RuleName rule, IReadOnlyList<(int Side, Condition Condition)> chosen, bool isWhole) =>
            (Rule, _chosen, IsWhole) = (rule, chosen, isWhole);

        // A range lies on the faces that its line is on, and not on those at the ends of the line.
        public bool IsOn(LatticeFace face) =>
            _chosen.All(each => each.Side == face.Side
                ? each.Condition.HoldsForFace(face.IsLast)
                : each.Condition is RangeCondition);

        // Which part of a side is filled. A side without a range is filled from its start to its end.
        public bool TryGetRange(int side, int last, out int from, out int to)
        {
            (from, to) = (0, last);

            foreach (var range in _chosen.Where(each => each.Side == side).Select(each => each.Condition)
                .OfType<RangeCondition>())
            {
                if (!range.TryGetRange(last, out var low, out var high)) return false;
                (from, to) = (Math.Max(from, low), Math.Min(to, high));
            }

            return from < to;
        }
    }
}
