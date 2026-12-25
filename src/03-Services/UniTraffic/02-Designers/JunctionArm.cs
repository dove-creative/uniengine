using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // The end of an Avenue as it lies at a Junction, seen from there: the left side of an Avenue that ends here is on
    // the right.
    internal class JunctionArm
    {
        // Front --------------------
        public AvenueEnd End { get; }
        public Avenue Avenue => End.Avenue;
        // The outer lines of the area.
        public (Vector2 Left, Vector2 Right) Outer { get; }
        // Where the pavement ends.
        public (Vector2 Left, Vector2 Right) Edge { get; }
        public (Outline Left, Outline Right) Outlines { get; }
        public Vector2 Middle => (Outer.Left + Outer.Right) / 2f;
        public bool IsStart => End.Side == SpineSide.Start;

        // Internal
        private readonly AvenueShape _shape;
        private readonly IReadOnlyList<Band> _bands;
        private readonly float[] _sides;


        // Content --------------------
        // Construction
        private JunctionArm(AvenueEnd end, AvenueShape shape)
        {
            (End, _shape) = (end, shape);
            (_bands, _sides) = shape.GetEnd(end.Side);
            var (left, right) = (FindOutline(true), FindOutline(false));
            Outlines = Turn(left, right);
            Outer = Turn(GetPosition(0), GetPosition(_bands.Count));
            Edge = Turn(
                shape.GetEdge(left, left.GetEnd(IsStart)), shape.GetEdge(right, right.GetEnd(IsStart)));
        }

        // Null for an Avenue that has no lanes left there.
        public static JunctionArm Create(AvenueEnd end, AvenueShape shape) =>
            shape == null || shape.GetEnd(end.Side).Bands.Count == 0 ? null : new JunctionArm(end, shape);

        private Outline FindOutline(bool isLeft)
        {
            var outlines = _shape.Outlines.Where(outline => outline.IsLeft == isLeft);
            return IsStart ? outlines.First() : outlines.Last();
        }

        private (T Left, T Right) Turn<T>(T left, T right) => IsStart ? (left, right) : (right, left);

        // Lanes --------------------
        private Vector2 GetPosition(int side) => _shape.GetPosition((End.Along, _sides[side]));

        // The side on the left or on the right of a lane for its driver.
        private int GetSide(Lane lane, bool isLeft = true)
        {
            var way = Avenue.GetWay(lane);
            var offset = (IsStart ? way.From : way.To).Side;
            var band = Enumerable.Range(0, _bands.Count)
                .OrderBy(i => Math.Abs((_sides[i] + _sides[i + 1]) / 2f - offset)).First();
            return Avenue.GetDirection(lane) == LaneDirection.Forward == isLeft ? band : band + 1;
        }

        public Vector2 GetLeft(Lane lane) => GetPosition(GetSide(lane));
        public Vector2 GetRight(Lane lane) => GetPosition(GetSide(lane, false));

        // The line there, but nothing for an outer one, which is there anyway.
        public RoadMaterial? GetLeftLine(Lane lane) => GetLine(GetSide(lane));
        public RoadMaterial? GetRightLine(Lane lane) => GetLine(GetSide(lane, false));

        private RoadMaterial? GetLine(int side) =>
            side == 0 || side == _bands.Count ? null : Band.GetLine(_bands, side);

        // Across all lanes that come in side by side, with the Avenue on the right.
        public void DrawStops(DesignSketch sketch, float width)
        {
            var inbound = IsStart ? LaneDirection.Backward : LaneDirection.Forward;

            for (int i = 0; i < _bands.Count; i++)
            {
                if (!ComesIn(i)) continue;
                var first = i;
                while (i + 1 < _bands.Count && ComesIn(i + 1)) i++;
                var (left, right) = Turn(GetPosition(first), GetPosition(i + 1));
                sketch.AddLine(
                    RoadMaterial.White, DesignPath.Create(new[] { right, left }), width / 2f, width);
            }

            bool ComesIn(int band) => _bands[band].Kind == BandKind.Lane && _bands[band].Direction == inbound;
        }
    }
}
