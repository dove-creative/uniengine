using System;
using System.Linq;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Selects lanes with one click after another. The first click beside them that a road can be drawn to is the end of
    // that road.
    internal class SelectLanesWork : TdlWork
    {
        public override OperationInfo Update(object input)
        {
            if (!(input is TdlSignal.Click)) return Running(input);

            if (Manipulator.PointedLane is { } pointed)
            {
                Brush.Lanes = Select(Brush.Lanes, pointed);
                return Running(TdlClick.Selected);
            }

            return Brush.Lanes == null ? Running(TdlClick.None)
                : Brush.CanDraw ? Success(input) : Running(TdlClick.Refused);
        }

        // One more together with all that lie between, because they have to lie beside each other. Outer ones can be
        // let go of again.
        private LanePick Select(LanePick lanes, LanePick pointed)
        {
            if (lanes == null || lanes.Avenue != pointed.Avenue
                || MathF.Abs(lanes.Along - pointed.Along) > Manipulator.SelectDistance) return pointed;

            var order = LanePick.FindLanes(lanes.Avenue, lanes.Along);
            var (first, last) = (order.IndexOf(lanes.Lanes[0]), order.IndexOf(lanes.Lanes[^1]));
            var (left, right) = (order.IndexOf(pointed.Lanes[0]), order.IndexOf(pointed.Lanes[^1]));
            // One that has begun or ended in between does not reach the place.
            if (first < 0 || last < 0 || left < 0 || right < 0) return pointed;
            if (left == first && right == last) return null;

            (first, last) = left == first && right < last ? (right + 1, last)
                : right == last && left > first ? (first, left - 1)
                : (Math.Min(first, left), Math.Max(last, right));

            return new LanePick(lanes.Avenue, lanes.Along, order.Skip(first).Take(last - first + 1).ToArray());
        }
    }
}
