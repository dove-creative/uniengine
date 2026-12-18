using System;

namespace BlackThunder.LineCraft
{
    // A point as the conditions see it. A stop is an end or a corner of its line.
    internal readonly struct Spot
    {
        public int Index { get; }
        public int Last { get; }
        public bool IsStop { get; }

        public Spot(int index, int last, bool isCorner) =>
            (Index, Last, IsStop) = (index, last, isCorner || index == 0 || index == last);
    }

    // The number of a point, which can also be the last one, however many there are.
    internal readonly struct PointIndex
    {
        // Internal
        private readonly int _value;
        private readonly bool _isLast;


        // Content
        public PointIndex(int value) => (_value, _isLast) = (value, false);
        private PointIndex(bool isLast) => (_value, _isLast) = (0, isLast);

        public static PointIndex Last => new(true);

        // Whether it is always an end of the line, and which one.
        public bool IsEnd(bool isLast) => isLast ? _isLast : !_isLast && _value == 0;

        public int Get(int last) => _isLast ? last : _value;
    }

    // Chooses points of a line. A range also chooses the ways between them.
    internal abstract class Condition
    {
        public abstract bool Holds(Spot spot);
        // Whether it holds for the whole way from a point to the next one.
        public virtual bool HoldsBehind(int index, int last) => false;
        // Whether it chooses the face of a box at an end of the line. Only = first and = last do, so that no face comes
        // and goes with the number of points.
        public virtual bool HoldsForFace(bool isLast) => false;
    }

    internal class StopCondition : Condition
    {
        private readonly bool _isStop;

        public StopCondition(bool isStop) => _isStop = isStop;

        public override bool Holds(Spot spot) => spot.IsStop == _isStop;
    }

    // Compares the number of a point, or what is left of it after a division.
    internal class IndexCondition : Condition
    {
        // Internal
        private readonly int? _divisor;
        private readonly string _sign;
        private readonly PointIndex _index;


        // Content
        public IndexCondition(int? divisor, string sign, PointIndex index) =>
            (_divisor, _sign, _index) = (divisor, sign, index);

        public override bool Holds(Spot spot)
        {
            var value = _divisor is { } divisor ? spot.Index % divisor : spot.Index;
            var difference = value.CompareTo(_index.Get(spot.Last));

            return _sign switch
            {
                "=" => difference == 0,
                "!=" => difference != 0,
                "<" => difference < 0,
                "<=" => difference <= 0,
                ">" => difference > 0,
                ">=" => difference >= 0,
                _ => throw new InvalidOperationException($"There is no comparison '{_sign}'."),
            };
        }

        public override bool HoldsForFace(bool isLast) => _divisor == null && _sign == "=" && _index.IsEnd(isLast);
    }

    // The points from one number to another, with or without each of the two, and the ways between them.
    internal class RangeCondition : Condition
    {
        // Internal
        private readonly PointIndex _from;
        private readonly PointIndex _to;
        private readonly bool _includesFrom;
        private readonly bool _includesTo;


        // Content
        // BETWEEN has both of them, as in SQL.
        public RangeCondition(PointIndex from, PointIndex to) : this(from, true, to, true) { }

        public RangeCondition(PointIndex from, bool includesFrom, PointIndex to, bool includesTo) =>
            (_from, _includesFrom, _to, _includesTo) = (from, includesFrom, to, includesTo);

        public override bool Holds(Spot spot) =>
            TryGetRange(spot.Last, out var from, out var to)
            && (_includesFrom ? from <= spot.Index : from < spot.Index)
            && (_includesTo ? spot.Index <= to : spot.Index < to);

        // The ways between the two points belong to it, whether the points themselves do or not.
        public override bool HoldsBehind(int index, int last) =>
            TryGetRange(last, out var from, out var to) && from <= index && index < to;

        // Nothing is in a range that ends at a point which the line does not have.
        public bool TryGetRange(int last, out int from, out int to)
        {
            (from, to) = (_from.Get(last), _to.Get(last));
            return from <= to && to <= last;
        }
    }
}
