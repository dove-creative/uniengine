using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // The end of an Avenue as it lies at a Junction, seen from there: the left side of an Avenue that ends here is on
    // the right. At an Opening it is only that of some lanes, and the others go on beside it.
    internal class JunctionArm
    {
        // Front --------------------
        public AvenueEnd End { get; }
        public Avenue Avenue => End.Avenue;
        // The outer lines of the area.
        public (Vector2 Left, Vector2 Right) Outer { get; }
        // Where the pavement ends.
        public (Vector2 Left, Vector2 Right) Edge { get; }
        // Of the lanes at an Opening, where the others lie beside them.
        public float InnerSide => _sides[End.Opening?.IsRight == true ? 0 : _bands.Count];
        public Vector2 Middle => (Outer.Left + Outer.Right) / 2f;
        public bool IsStart => End.Side == SpineSide.Start;
        // Away from the Junction.
        public Vector2 Way => Avenue.Spine.GetDirection(End.Along) * (IsStart ? 1f : -1f);

        // Internal
        private readonly AvenueShape _shape;
        private readonly IReadOnlyList<Band> _bands;
        private readonly float[] _sides;


        // Content --------------------
        // Construction
        private JunctionArm(AvenueEnd end, AvenueShape shape)
        {
            (End, _shape) = (end, shape);
            (_bands, _sides) = shape.GetEnd(end);
            Outer = Turn(GetPosition(0), GetPosition(_bands.Count));
            var opening = end.Opening;
            Edge = Turn(GetEdge(0, opening?.IsRight != true), GetEdge(_bands.Count, opening?.IsRight != false));
        }

        // Null for an Avenue that has no lanes left there.
        public static JunctionArm Create(AvenueEnd end, AvenueShape shape) =>
            shape == null || shape.GetEnd(end).Bands.Count == 0 ? null : new JunctionArm(end, shape);

        private (T Left, T Right) Turn<T>(T left, T right) => IsStart ? (left, right) : (right, left);

        // Lanes --------------------
        private Vector2 GetPosition(int side) => _shape.GetPosition((End.Along, _sides[side]));

        // The outer line on one side, from the Junction on.
        public IEnumerable<Vector2> GetSide(bool isLeft, float length) =>
            Follow(_sides[isLeft == IsStart ? 0 : _bands.Count], IsStart, length);

        // The same for the lanes that go on beside an Opening where the others are not there any more.
        public IEnumerable<Vector2> GetRest(float side, float length) => Follow(side, !IsStart, length);

        // Along the Spine or back, up to its end at most.
        private IEnumerable<Vector2> Follow(float side, bool isForward, float length)
        {
            length = Math.Min(length, isForward ? Avenue.Spine.Length - End.Along : End.Along);
            var count = Math.Max(1, (int)MathF.Ceiling(length / LaneWay.HingeGap));
            for (int i = 0; i <= count; i++)
                yield return _shape.GetPosition((End.Along + (isForward ? 1f : -1f) * length * i / count, side));
        }

        // Where the shoulder ends. Beside other lanes there is none.
        private Vector2 GetEdge(int side, bool isOuter) => _shape.GetPosition((End.Along, _sides[side]
            + (!isOuter ? 0f : side == 0 ? -Avenue.Shoulder : Avenue.Shoulder)));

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

        public (Band Lane, float Side)? FindBeside() => _shape.FindBeside(End);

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
