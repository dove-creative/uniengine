using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    // What lies across an Avenue at each place along its Spine. Everything is measured from the Spine, to the right.
    internal class AvenueProfile
    {
        // Front --------------------
        // Between two places where lanes start or end, the same lanes lie beside each other.
        public class Stretch
        {
            public float From;
            public float To;
            // From the left to the right.
            public IReadOnlyList<Strand> Lanes;
        }

        // A part of the Avenue with the same bands. Its sides are one more than the bands.
        public class Run
        {
            public IReadOnlyList<Band> Bands;
            public List<(float Distance, float[] Sides)> Places = new();
        }

        public float Length { get; }
        // The one of the widest lane.
        public float LaneWidth { get; }
        public IReadOnlyList<Strand> Strands { get; }
        public IReadOnlyList<Stretch> Stretches { get; }
        // All along the Spine. Where no lane is, a run has no bands.
        public IReadOnlyList<Run> Runs { get; }

        // Internal
        // Ends that are nearer to each other are at the same place.
        internal const float PlaceTolerance = 0.01f;
        private const float ChangeTolerance = 0.0001f;
        private readonly float[] _places;
        private readonly ClosingPass _ahead;
        private readonly ClosingPass _back;


        // Content --------------------
        // Construction
        public AvenueProfile(Avenue avenue)
        {
            Length = avenue.Spine.Length;
            Strands = Strand.Find(avenue);
            LaneWidth = Strands.Max(strand => strand.Width);
            _places = FindPlaces().ToArray();
            Stretches = _places.Zip(_places.Skip(1), (from, to) => new Stretch
            {
                From = from,
                To = to,
                Lanes = Strands
                    .Where(lane => GetPlace(lane, SpineSide.Start) <= from && GetPlace(lane, SpineSide.End) >= to)
                    .OrderBy(lane => lane.GetOffset((from + to) / 2f)).ToArray(),
            }).ToArray();
            (_ahead, _back) = (new ClosingPass(this, false), new ClosingPass(this, true));
            Runs = FindRuns();
        }

        // Where the lanes start and end.
        private IEnumerable<float> FindPlaces()
        {
            var last = 0f;
            yield return last;

            foreach (var place in Strands.SelectMany(lane => new[] { lane.From, lane.To }).OrderBy(each => each))
            {
                if (place - last <= PlaceTolerance || Length - place <= PlaceTolerance) continue;
                yield return last = place;
            }

            yield return Length;
        }

        public float GetPlace(Strand lane, SpineSide side) =>
            _places.OrderBy(place => Math.Abs(place - lane.GetPlace(side))).First();

        // Runs --------------------
        private List<Run> FindRuns()
        {
            var runs = new List<Run>();

            for (int stretch = 0; stretch < Stretches.Count; stretch++)
            {
                Run run = null;
                var last = 0f;

                foreach (var place in GetSteps(stretch))
                {
                    var (bands, sides) = Look(stretch, place);

                    // The bands can change more than once on the way from the last place.
                    while (run != null && !run.Bands.SequenceEqual(bands))
                    {
                        var (before, after) = FindChange(stretch, run.Bands, last, place);
                        run.Places.Add((after, Look(stretch, before).Sides));
                        Start(Look(stretch, after), after);
                    }

                    if (run == null) Start((bands, sides), place);
                    else if (place > last) run.Places.Add((place, sides));
                    last = place;
                }

                void Start((List<Band> Bands, float[] Sides) found, float place)
                {
                    runs.Add(run = new Run { Bands = found.Bands });
                    run.Places.Add((place, found.Sides));
                    last = place;
                }
            }

            return runs;
        }

        // Near enough to each other to show everything that moves.
        private IEnumerable<float> GetSteps(int index)
        {
            var stretch = Stretches[index];
            var holds = new[] { (Pass: _ahead, IsBack: false), (Pass: _back, IsBack: true) }.SelectMany(each =>
                Enumerable.Range(0, stretch.Lanes.Count + 1).Select(gap => each.Pass.Get(index, gap))
                    .SelectMany(gap => new[] { gap.Left, gap.Right }).Where(hold => hold != null)
                    .Select(hold => each.IsBack
                        ? (From: Length - hold.From - hold.Length, To: Length - hold.From)
                        : (From: hold.From, To: hold.From + hold.Length))).ToArray();
            // Between both sides of an Opening nothing else might tell that there is one.
            var points = stretch.Lanes.SelectMany(lane =>
                lane.Places.Concat(lane.Gaps.Select(gap => (gap.From + gap.To) / 2f)));
            var stops = points.Concat(holds.SelectMany(hold => new[] { hold.From, hold.To }))
                .Where(place => place > stretch.From && place < stretch.To)
                .Append(stretch.From).Append(stretch.To).Distinct().OrderBy(place => place).ToArray();
            yield return stops[0];

            for (int i = 1; i < stops.Length; i++)
            {
                var (from, to) = (stops[i - 1], stops[i]);
                var middle = (from + to) / 2f;
                var isMoving = holds.Any(hold => hold.From < middle && hold.To > middle)
                    || stretch.Lanes.Any(lane => lane.IsMovingOver(middle));
                var count = isMoving ? LaneWay.CountParts(to - from) : 1;
                for (int step = 1; step < count; step++) yield return from + (to - from) * step / count;
                yield return to;
            }
        }

        private (float Before, float After) FindChange(int stretch, IReadOnlyList<Band> bands, float from, float to)
        {
            while (to - from > ChangeTolerance)
            {
                var middle = (from + to) / 2f;
                if (middle <= from || middle >= to) break;
                if (Look(stretch, middle).Bands.SequenceEqual(bands)) from = middle;
                else to = middle;
            }

            return (from, to);
        }

        // Bands --------------------
        // Where lanes start or end it is what lies on one side of the place.
        public (IReadOnlyList<Band> Bands, float[] Sides) Look(float place, SpineSide side)
        {
            var index = Enumerable.Range(0, Stretches.Count).First(i => i == Stretches.Count - 1
                || (side == SpineSide.End ? place <= Stretches[i].To + PlaceTolerance
                    : place < Stretches[i].To - PlaceTolerance));
            return Look(index, place);
        }

        private (List<Band> Bands, float[] Sides) Look(int index, float place)
        {
            var lanes = Stretches[index].Lanes;
            var bands = new List<Band>();
            var sides = new List<float>();

            for (int gap = 0; gap <= lanes.Count; gap++)
            {
                var left = gap == 0 ? null : (float?)(lanes[gap - 1].GetOffset(place) + lanes[gap - 1].Width / 2f);
                var right = gap == lanes.Count ? null : (float?)(lanes[gap].GetOffset(place) - lanes[gap].Width / 2f);
                var between = Lay(
                    _ahead.Get(index, gap), _back.Get(index, gap), left, right,
                    _ahead.ToPass(place), _back.ToPass(place));

                foreach (var (band, from, to) in between) Add(band, from, to);
                if (right is { } start)
                    Add(new Band(BandKind.Lane, lanes[gap].Direction, lanes[gap].IsOpen(place)), start,
                        start + lanes[gap].Width);
            }

            // What closed outside of a hatching can be gone a little before it.
            while (bands.Count > 0 && bands[0].Kind == BandKind.Hatch) Remove(0, 0);
            while (bands.Count > 0 && bands[bands.Count - 1].Kind == BandKind.Hatch)
                Remove(bands.Count - 1, sides.Count - 1);

            return (bands, sides.ToArray());

            void Remove(int band, int side)
            {
                bands.RemoveAt(band);
                sides.RemoveAt(side);
            }

            void Add(Band band, float from, float to)
            {
                if (sides.Count == 0) sides.Add(from);
                bands.Add(band);
                sides.Add(to);
            }
        }

        // What lies between two lanes, or outside of the only one that is there: what closes from either end of the
        // Avenue, and a hatching where that leaves something free.
        public static List<(Band Band, float From, float To)> Lay(
            ClosingPass.Gap ahead, ClosingPass.Gap back, float? left, float? right, float aheadPlace, float backPlace)
        {
            var bands = new List<(Band Band, float From, float To)>();
            if (right - left <= ClosingPass.MinWidth) return bands;

            // Without any lane both go around the same place.
            var isAhead = GetWidth(ahead.Left, aheadPlace) + GetWidth(ahead.Right, aheadPlace)
                >= GetWidth(back.Left, backPlace) + GetWidth(back.Right, backPlace);
            var isAlone = left == null && right == null;
            var (lefts, rights) = (
                Choose(ahead.Left, back.Left, isAlone ? isAhead : (bool?)null),
                Choose(ahead.Right, back.Right, isAlone ? isAhead : (bool?)null));
            var total = lefts.Concat(rights).Sum(each => each.Width);
            var free = isAlone || left == null || right == null ? float.PositiveInfinity : (right - left).Value;
            var rate = total > free ? free / total : 1f;
            var middle = isAhead ? ahead.Middle : back.Middle;

            var place = left ?? middle;
            foreach (var (band, width) in lefts)
            {
                Add(band, place, place + width * rate);
                place += width * rate;
            }

            var others = new List<(Band Band, float From, float To)>();
            place = right ?? middle;
            foreach (var (band, width) in rights)
            {
                others.Insert(0, (band, place - width * rate, place));
                place -= width * rate;
            }

            if (isAlone || left == null)
            {
                bands.InsertRange(0, others.Where(each => each.To - each.From > ClosingPass.MinWidth));
                return bands;
            }

            if (right == null) return bands;
            var end = bands.Count > 0 ? bands[bands.Count - 1].To : left.Value;
            var next = others.Count > 0 ? others[0].From : right.Value;
            if (next - end > ClosingPass.MinWidth) Add(new Band(BandKind.Hatch), end, next);
            foreach (var each in others) Add(each.Band, each.From, each.To);
            Close();

            return bands;

            void Add(Band band, float from, float to)
            {
                if (to - from <= ClosingPass.MinWidth) return;
                // Hatchings next to each other are one.
                if (bands.Count > 0 && band.Kind == BandKind.Hatch && bands[bands.Count - 1].Band.Kind == band.Kind)
                    bands[bands.Count - 1] = (band, bands[bands.Count - 1].From, to);
                else bands.Add((band, from, to));
            }

            // What was too narrow belongs to its neighbor.
            void Close()
            {
                for (int i = 0; i < bands.Count; i++)
                    bands[i] = (
                        bands[i].Band,
                        i == 0 ? left.Value : bands[i - 1].To,
                        i == bands.Count - 1 ? right.Value : bands[i].To);
            }

            (Band Band, float Width)[] Choose(ClosingPass.Hold one, ClosingPass.Hold other, bool? isOne)
            {
                var takesOne = isOne ?? GetWidth(one, aheadPlace) >= GetWidth(other, backPlace);
                var (hold, distance) = takesOne ? (one, aheadPlace) : (other, backPlace);
                return GetWidth(hold, distance) == 0f
                    ? Array.Empty<(Band, float)>()
                    : hold.GetBands(distance).ToArray();
            }

            static float GetWidth(ClosingPass.Hold hold, float distance) => hold?.GetWidth(distance) ?? 0f;
        }
    }
}
