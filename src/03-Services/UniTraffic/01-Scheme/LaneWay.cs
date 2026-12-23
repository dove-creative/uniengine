using System;
using System.Collections.Generic;

namespace BlackThunder.UniTraffic
{
    // The way of a lane beside its Spine, in the order of the Spine whichever way the vehicles drive. Between two
    // different sides it moves over smoothly.
    internal readonly struct LaneWay
    {
        // Front --------------------
        public SpinePoint From { get; }
        public SpinePoint To { get; }
        public float Width { get; }
        public bool IsMovingOver => MathF.Abs(From.Side - To.Side) > SideTolerance;

        // Internal
        // The longest way between two bends of a curve. With it a soft curve is nowhere farther from its shape than
        // about a 300th of a lane.
        public const float HingeGap = 0.5f;
        // How many parts a change of the side has at least.
        public const int TurnParts = 16;
        private const float SideTolerance = 0.001f;
        // How far beside each other two lanes have to lie to touch and not to overlap.
        private const float WidthTolerance = 0.001f;


        // Content --------------------
        public LaneWay(SpinePoint start, SpinePoint end, float width)
        {
            (From, To) = start.Along <= end.Along ? (start, end) : (end, start);
            Width = width;
        }

        // Before and behind the lane it is the side at its end.
        public float GetSide(float along)
        {
            if (!IsMovingOver) return From.Side;
            var rate = Math.Clamp((along - From.Along) / (To.Along - From.Along), 0f, 1f);
            return From.Side + (To.Side - From.Side) * rate * rate * (3f - 2f * rate);
        }

        // Near enough to each other to show how it moves over.
        public IEnumerable<SpinePoint> GetPlaces()
        {
            var length = To.Along - From.Along;
            var count = IsMovingOver ? CountParts(length) : 1;
            yield return From;
            for (int step = 1; step < count; step++)
            {
                var along = From.Along + length * step / count;
                yield return new SpinePoint(along, GetSide(along));
            }
            yield return To;
        }

        public static int CountParts(float length) => Math.Max(TurnParts, (int)MathF.Ceiling(length / HingeGap));

        public bool Overlaps(LaneWay other)
        {
            var (from, to) = (Math.Max(From.Along, other.From.Along), Math.Min(To.Along, other.To.Along));
            if (to - from <= Spine.MinGap / 10f) return false;

            var least = (Width + other.Width) / 2f - WidthTolerance;
            var count = IsMovingOver || other.IsMovingOver ? CountParts(to - from) : 1;
            var isRight = GetSide(from) > other.GetSide(from);

            for (int step = 0; step <= count; step++)
            {
                var along = from + (to - from) * step / count;
                var gap = GetSide(along) - other.GetSide(along);
                if ((isRight ? gap : -gap) < least) return true;
            }

            return false;
        }
    }
}
