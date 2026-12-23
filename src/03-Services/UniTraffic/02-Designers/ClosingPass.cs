using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    // Finds how lanes close behind their ends: what lay between two others narrows smoothly until it is gone. Along the
    // Spine in the other direction it finds how they open before their starts.
    internal class ClosingPass
    {
        // Front --------------------
        // How long a closing is in widths of the widest lane, when nothing is in its way.
        public const float LengthInLanes = 3f;
        // What is narrower does not count.
        public const float MinWidth = 0.001f;

        // What lies beside a lane and becomes narrower, from the lane to the outside.
        public class Hold
        {
            public IReadOnlyList<(Band Band, float Width)> Bands;
            public float From;
            public float Length;
            // Between two lanes a hatching stays as wide as it is.
            public bool KeepsHatch;

            public float GetRate(float distance)
            {
                var rate = Math.Clamp((distance - From) / Length, 0f, 1f);
                return 1f - rate * rate * (3f - 2f * rate);
            }

            public IEnumerable<(Band Band, float Width)> GetBands(float distance)
            {
                var rate = GetRate(distance);
                return Bands.Select(each =>
                    (each.Band, KeepsHatch && each.Band.Kind == BandKind.Hatch ? each.Width : each.Width * rate));
            }

            public float GetWidth(float distance) =>
                GetRate(distance) == 0f ? 0f : GetBands(distance).Sum(each => each.Width);
        }

        // What closes between two neighbors: beside the left one, and beside the right one. Without any lane it closes
        // around a place.
        public struct Gap
        {
            public Hold Left;
            public Hold Right;
            public float Middle;
        }

        // Internal
        private readonly AvenueProfile _profile;
        private readonly bool _isBackward;
        // For each stretch of the Avenue and each gap beside its lanes, in the order of the pass.
        private readonly Gap[][] _gaps;


        // Content --------------------
        // Construction
        public ClosingPass(AvenueProfile profile, bool isBackward)
        {
            (_profile, _isBackward) = (profile, isBackward);
            _gaps = new Gap[profile.Stretches.Count][];

            for (int i = 0; i < _gaps.Length; i++)
            {
                var lanes = GetLanes(i);
                _gaps[i] = new Gap[lanes.Count + 1];
                if (i == 0) continue;

                for (int gap = 0; gap <= lanes.Count; gap++)
                    _gaps[i][gap] = Close(i, lanes.ElementAtOrDefault(gap - 1), lanes.ElementAtOrDefault(gap));
            }
        }

        public Gap Get(int stretch, int gap) => _gaps[ToIndex(stretch)][gap];

        public float ToPass(float distance) => _isBackward ? _profile.Length - distance : distance;

        // Order of the pass --------------------
        private int ToIndex(int stretch) => _isBackward ? _gaps.Length - 1 - stretch : stretch;
        private IReadOnlyList<Strand> GetLanes(int index) => _profile.Stretches[ToIndex(index)].Lanes;
        private float GetStart(int index) =>
            _isBackward ? ToPass(_profile.Stretches[ToIndex(index)].To) : _profile.Stretches[ToIndex(index)].From;
        private float GetEnd(int index) =>
            _isBackward ? ToPass(_profile.Stretches[ToIndex(index)].From) : _profile.Stretches[ToIndex(index)].To;

        private float GetFrom(Strand lane) =>
            _isBackward ? ToPass(_profile.GetPlace(lane, SpineSide.End)) : _profile.GetPlace(lane, SpineSide.Start);
        private float GetTo(Strand lane) =>
            _isBackward ? ToPass(_profile.GetPlace(lane, SpineSide.Start)) : _profile.GetPlace(lane, SpineSide.End);
        private bool GoesOn(Strand lane) => lane.GoesOn(_isBackward ? SpineSide.Start : SpineSide.End);
        private float GetOffset(Strand lane, float distance) => lane.GetOffset(ToPass(distance));
        private float GetLeft(Strand lane, float distance) => GetOffset(lane, distance) - lane.Width / 2f;
        private float GetRight(Strand lane, float distance) => GetOffset(lane, distance) + lane.Width / 2f;

        // Closings --------------------
        // The gap between two lanes, or beside the outer one, from the start of a stretch.
        private Gap Close(int index, Strand left, Strand right)
        {
            var place = GetStart(index);
            var before = GetLanes(index - 1);
            var known = left != null ? IndexOf(before, left) + 1 : right != null ? IndexOf(before, right) : -1;

            // Nothing has happened between the same neighbors.
            if (known >= 0 && (left == null || known > 0)
                && before.ElementAtOrDefault(known - 1) == left && before.ElementAtOrDefault(known) == right)
                return _gaps[index - 1][known];

            var bands = Look(index - 1, place);
            if (left != null) bands = Clip(bands, GetRight(left, place), float.PositiveInfinity);
            if (right != null) bands = Clip(bands, float.NegativeInfinity, GetLeft(right, place));

            return left != null && right != null ? CloseBetween(bands, left, right, place)
                : left != null ? new Gap { Left = CloseBeside(bands, left, GetRight(left, place), place, 1f) }
                : right != null ? new Gap
                    { Right = CloseBeside(Mirror(bands), right, -GetLeft(right, place), place, -1f) }
                : CloseAlone(bands, place, GetEnd(index));
        }

        private static int IndexOf(IReadOnlyList<Strand> lanes, Strand lane)
        {
            for (int i = 0; i < lanes.Count; i++)
                if (lanes[i] == lane) return i;
            return int.MinValue / 2;
        }

        // All across the Avenue at the end of a stretch, where some of its lanes end.
        private List<(Band Band, float From, float To)> Look(int index, float place)
        {
            var lanes = GetLanes(index);
            var bands = new List<(Band Band, float From, float To)>();

            for (int gap = 0; gap <= lanes.Count; gap++)
            {
                var (left, right) = (lanes.ElementAtOrDefault(gap - 1), lanes.ElementAtOrDefault(gap));
                bands.AddRange(AvenueProfile.Lay(
                    _gaps[index][gap],
                    default,
                    left == null ? null : (float?)GetRight(left, place),
                    right == null ? null : (float?)GetLeft(right, place),
                    place,
                    place));
                if (right == null) continue;

                var kind = GetTo(right) > place ? BandKind.Lane : GoesOn(right) ? BandKind.Gone : BandKind.Closing;
                bands.Add((new Band(kind, right.Direction), GetLeft(right, place), GetRight(right, place)));
            }

            return bands;
        }

        private static List<(Band Band, float From, float To)> Clip(
            List<(Band Band, float From, float To)> bands, float from, float to) => bands
            .Select(each => (each.Band, From: Math.Max(each.From, from), To: Math.Min(each.To, to)))
            .Where(each => each.To - each.From > MinWidth).ToList();

        private static List<(Band Band, float From, float To)> Mirror(
            IEnumerable<(Band Band, float From, float To)> bands) =>
            bands.Reverse().Select(each => (each.Band, -each.To, -each.From)).ToList();

        // Beyond the outer lane everything narrows together. What lies outside of a lane that goes on elsewhere has
        // nothing to lie beside any more.
        private Hold CloseBeside(
            List<(Band Band, float From, float To)> bands, Strand lane, float side, float place, float sign)
        {
            bands = Fill(bands.TakeWhile(each => each.Band.Kind != BandKind.Gone), side);
            while (bands.Count > 0 && bands[bands.Count - 1].Band.Kind == BandKind.Hatch)
                bands.RemoveAt(bands.Count - 1);
            if (bands.Count == 0) return null;

            return new Hold
            {
                Bands = bands.Select(each => (each.Band, each.To - each.From)).ToArray(),
                From = place,
                Length = GetLength(bands, sign, place, lane),
            };
        }

        // Without any lane it narrows to the place that is the nearest to the Spine. The other half of the way to the
        // next lane is for what opens before that one.
        private Gap CloseAlone(List<(Band Band, float From, float To)> bands, float place, float end)
        {
            var rest = bands.Where(each => each.Band.Kind != BandKind.Gone).ToList();
            if (rest.Count == 0) return default;

            var middle = Math.Clamp(0f, rest[0].From, rest[rest.Count - 1].To);
            return new Gap
            {
                Middle = middle,
                Left = CloseAside(Clip(rest, middle, float.PositiveInfinity), middle, 1f),
                Right = CloseAside(Mirror(Clip(rest, float.NegativeInfinity, middle)), -middle, -1f),
            };

            float GetReach() => end < _profile.Length ? (end - place) / 2f : end - place;

            Hold CloseAside(List<(Band Band, float From, float To)> part, float side, float sign)
            {
                part = Fill(part, side);
                return part.Count == 0 ? null : new Hold
                {
                    Bands = part.Select(each => (each.Band, each.To - each.From)).ToArray(),
                    From = place,
                    Length = Math.Min(GetLength(part, sign, place), GetReach()),
                };
            }
        }

        // Between two lanes each closing narrows to one of them, and a hatching takes its place.
        private Gap CloseBetween(List<(Band Band, float From, float To)> bands, Strand left, Strand right, float place)
        {
            var (from, to) = (GetRight(left, place), GetLeft(right, place));
            if (to - from <= MinWidth) return default;

            bands = Fill(bands, from);
            var closings = Enumerable.Range(0, bands.Count)
                .Where(i => bands[i].Band.Kind == BandKind.Closing).ToArray();
            if (closings.Length == 0) return default;

            var isRight = (from + to) / 2f >= 0f;
            // How many of them belong to the left neighbor.
            var count = Enumerable.Range(0, closings.Length + 1)
                .OrderByDescending(split => closings.Select((i, order) => GetFit(i, order < split)).Sum())
                .ThenBy(split => isRight ? split : -split).First();
            var (last, first) = (
                count == 0 ? -1 : closings[count - 1], count == closings.Length ? bands.Count : closings[count]);
            var isFull = closings.Length == bands.Count && to - bands[bands.Count - 1].To <= MinWidth;
            // Lanes that move together close it on their own.
            var end = isFull ? FindMeeting(left, right, place) : null;
            var length = end - place ?? GetLength(bands.Where((_, i) => closings.Contains(i)), 1f, place, left, right);

            return new Gap
            {
                Left = CreateHold(bands.Take(last + 1)),
                Right = CreateHold(Fill(Mirror(bands.Skip(first)), -to)),
            };

            // It belongs to the neighbor that it touches, and then to the one with the same direction.
            float GetFit(int index, bool isLeft)
            {
                var between = isLeft ? bands.Take(index) : bands.Skip(index + 1);
                var neighbor = isLeft ? left : right;
                var isBeside = between.All(each => each.Band.Kind == BandKind.Closing)
                    && (isLeft || to - bands[bands.Count - 1].To <= MinWidth);
                return (isBeside ? 2f : 0f) + (neighbor.Direction == bands[index].Band.Direction ? 1f : 0f);
            }

            Hold CreateHold(IEnumerable<(Band Band, float From, float To)> part)
            {
                var widths = part.Select(each => (each.Band, each.To - each.From)).ToArray();
                return widths.Length == 0 ? null : new Hold
                {
                    Bands = widths,
                    From = place,
                    Length = length,
                    KeepsHatch = true,
                };
            }
        }

        // What has no band between a side and the others is without a lane.
        private static List<(Band Band, float From, float To)> Fill(
            IEnumerable<(Band Band, float From, float To)> bands, float side)
        {
            var filled = new List<(Band Band, float From, float To)>();

            foreach (var each in bands)
            {
                if (each.From - side > MinWidth) filled.Add((new Band(BandKind.Hatch), side, each.From));
                filled.Add(each.Band.Kind == BandKind.Gone
                    ? (new Band(BandKind.Hatch), each.From, each.To)
                    : (each.Band, Math.Max(side, each.From), each.To));
                side = each.To;
            }

            // Hatchings next to each other are one.
            for (int i = filled.Count - 1; i > 0; i--)
            {
                if (filled[i].Band.Kind != BandKind.Hatch || filled[i - 1].Band.Kind != BandKind.Hatch) continue;
                filled[i - 1] = (filled[i - 1].Band, filled[i - 1].From, filled[i].To);
                filled.RemoveAt(i);
            }

            return filled;
        }

        // Lengths --------------------
        // Two lanes that move together right from the start of a gap meet somewhere.
        private float? FindMeeting(Strand left, Strand right, float place)
        {
            foreach (var next in new[] { left, right }.Select(lane => GetNextPoint(lane, place)).OrderBy(each => each))
                if (next < Math.Min(GetTo(left), GetTo(right)) + MinWidth
                    && GetGap(next) <= MinWidth && GetGap((place + next) / 2f) < GetGap(place) - MinWidth)
                    return next;
            return null;

            float GetGap(float distance) => GetLeft(right, distance) - GetRight(left, distance);
        }

        private float GetNextPoint(Strand lane, float place) => lane.Places.Select(ToPass)
            .Where(distance => distance > place + AvenueProfile.PlaceTolerance)
            .DefaultIfEmpty(float.PositiveInfinity).Min();

        // It is done before the end of the Avenue and before a neighbor goes on elsewhere, and leaves half of the way
        // to the next lane at the same place.
        private float GetLength(
            IEnumerable<(Band Band, float From, float To)> bands, float sign, float place, params Strand[] neighbors)
        {
            var length = Math.Min(_profile.LaneWidth * LengthInLanes, _profile.Length - place);
            foreach (var neighbor in neighbors)
                if (neighbor != null && GoesOn(neighbor)) length = Math.Min(length, GetTo(neighbor) - place);

            var closing = bands.Where(each => each.Band.Kind == BandKind.Closing).ToArray();
            if (closing.Length == 0) return length;
            var (from, to) = (closing.Min(each => each.From), closing.Max(each => each.To));
            if (sign < 0f) (from, to) = (-to, -from);

            foreach (var lane in _profile.Strands)
            {
                var start = GetFrom(lane);
                if (start <= place) continue;
                var isThere = GetLeft(lane, start) < to - MinWidth && GetRight(lane, start) > from + MinWidth;
                if (isThere) length = Math.Min(length, (start - place) / 2f);
            }

            return length;
        }
    }
}
