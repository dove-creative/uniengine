using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// Bars along one to three Base Lines. The points of the others say where the bars along one of them stand, with a
    /// bar for every combination. A bar goes on to the outer side of the bars that it ends on.
    /// </summary>
    public class GridRule : Rule
    {
        // Front
        /// <summary>
        /// The bars along each Base Line. Without any, the line only places those along the others.
        /// </summary>
        public IReadOnlyList<BeamRule> Beams { get; }
        /// <summary>
        /// Whether bars also stand on the corners of a line that nobody added a point to.
        /// </summary>
        public bool HasBarsOnCorners { get; }


        // Content --------------------
        // Construction
        public GridRule(params BeamRule[] beams) : this(false, beams) { }
        public GridRule(bool hasBarsOnCorners, params BeamRule[] beams)
        {
            if (beams == null) throw new ArgumentNullException(nameof(beams));
            if (beams.Length < 1 || beams.Length > 3)
                throw new ArgumentException("A grid has one to three directions.", nameof(beams));

            Beams = Array.AsReadOnly(beams.ToArray());
            HasBarsOnCorners = hasBarsOnCorners;
        }

        // Bars
        protected internal override void Build(Blueprint blueprint)
        {
            if (blueprint.BaseLines.Count != Beams.Count)
                throw new ArgumentException("A grid has as many Base Lines as directions.", nameof(blueprint));

            for (int i = 0; i < Beams.Count; i++)
                if (Beams[i] != null) AddBars(blueprint, i, 0, new Point[Beams.Count]);
        }

        // Goes through the other lines one after another. The points say where the bar stands on each of them.
        private void AddBars(Blueprint blueprint, int index, int other, Point[] points)
        {
            if (other == index) other++;

            if (other >= Beams.Count)
            {
                AddBar(blueprint, index, points);
                return;
            }

            blueprint.ForEach(blueprint.BaseLines[other], point =>
            {
                if (point.Origin == PointOrigin.Corner && !HasBarsOnCorners) return;

                var next = points.ToArray();
                next[other] = point;
                AddBars(blueprint, index, other + 1, next);
            });
        }

        private void AddBar(Blueprint blueprint, int index, Point[] points)
        {
            var parent = blueprint.BaseLines[index];
            var line = blueprint.AddLine(parent, points.Where(point => point != null).ToArray());
            var bar = blueprint.AddChild(Beams[index], line);

            blueprint.OnSettled(() =>
            {
                if (line.Points.Count == 0) return;
                var start = GetReach(blueprint, index, points, parent.Points[0], -1f);
                var end = GetReach(blueprint, index, points, parent.Points[parent.Points.Count - 1], 1f);
                foreach (var shape in bar.Shapes) (shape.StartReach, shape.EndReach) = (start, end);
            });
        }

        // How far the bars that cross this one at one of its ends reach out of it.
        private float GetReach(Blueprint blueprint, int index, Point[] points, Point end, float side)
        {
            var crossing = points.ToArray();
            crossing[index] = end;
            var reach = 0f;

            for (int i = 0; i < Beams.Count; i++)
            {
                if (i == index || Beams[i] == null) continue;
                var frame = blueprint.GetFrame(blueprint.BaseLines[i], crossing[i].Direction, crossing);
                reach = Math.Max(reach, frame.GetRange(Beams[i].Section, end.Direction * side).Max);
            }

            return reach;
        }
    }
}
