using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Where Avenues cross. It only has lanes, each from the end of a lane that comes in to the start of one that
    /// leaves, and one lane can have several ways to go on. The Avenues can be edited afterwards, and a lane of the
    /// Junction only ends when one of both does not reach it any more.
    /// </summary>
    public class Junction : IDisposable
    {
        // Front --------------------
        // Lanes
        public IReadOnlyList<Lane> Lanes => _lanes;
        /// <summary>
        /// The lanes that have a dashed line on their left, which shows the way through the Junction.
        /// </summary>
        public IReadOnlyList<Lane> Guides => _guides;
        /// <summary>
        /// The ends of the Avenues that lie here, as far as a lane of the Junction starts or ends there.
        /// </summary>
        public IReadOnlyList<AvenueEnd> Ends => _lanes.SelectMany(lane => new[] { lane.Start, lane.End })
            .Distinct().Select(FindEnd).Where(end => end != null).Select(end => end.Value).Distinct().ToArray();

        // Property
        public bool IsDisposed { get; private set; }

        // Control
        /// <summary>
        /// The two ends of an Avenue that goes on through the Junction, if there is one. Its lines are painted on, it
        /// has no stop lines, and the others only join its near side, because nobody drives over its center line. It
        /// has to be set before the lanes are connected by the rule.
        /// </summary>
        public (AvenueEnd From, AvenueEnd To)? Through
        {
            get => _through;
            set
            {
                if (value is { } ends && ends.From == ends.To)
                    throw new ArgumentException("These are two different ends.", nameof(value));
                _through = value;
                Version++;
            }
        }
        /// <summary>
        /// The ends of Avenues that only branch off some lanes of another one here, such as a ramp. They have no stop
        /// line, and do not make a crossing out of the Junction. The rule does not know them, so their lanes are added
        /// one by one.
        /// </summary>
        public IReadOnlyCollection<AvenueEnd> Branches
        {
            get => _branches;
            set
            {
                _branches = value?.ToArray() ?? throw new ArgumentNullException(nameof(value));
                Version++;
            }
        }
        /// <summary>
        /// Whether a white line goes around the middle, only for its looks.
        /// </summary>
        public bool HasBox
        {
            get => _hasBox;
            set
            {
                _hasBox = value;
                Version++;
            }
        }

        // Internal
        // Another number after each change that shows on the ground.
        internal int Version { get; private set; }
        // Ends from one of which nobody turns into the other. Without them the rule goes by the angles of the ends.
        internal IReadOnlyCollection<(AvenueEnd, AvenueEnd)> Narrow { get; set; }
        private readonly List<Lane> _lanes = new();
        private readonly List<Lane> _guides = new();
        private readonly Dictionary<Lane, JoinShaper> _shapers = new();
        private (AvenueEnd From, AvenueEnd To)? _through;
        private AvenueEnd[] _branches = Array.Empty<AvenueEnd>();
        private bool _hasBox;


        // Content --------------------
        // Lanes
        /// <summary>
        /// Connects the lanes of some ends by the rule for traffic on the right side, which only counts their angles
        /// and lanes. Lanes that are there already stay, and nobody turns back into the same Avenue.
        /// </summary>
        public void ConnectLanes(params AvenueEnd[] ends)
        {
            ThrowIfDisposed();
            if (ends == null) throw new ArgumentNullException(nameof(ends));
            if (ends.Any(end => end.Avenue == null || end.Avenue.IsDisposed) || ends.Distinct().Count() != ends.Length)
                throw new ArgumentException("The ends must exist and be different.", nameof(ends));

            foreach (var (from, to) in FindTurns(ends))
                if (Find(from, to) == null) AddLane(from, to);
        }

        // By the angles that the Avenues have now. Lanes that the rule does not have any more end.
        internal void ReconnectLanes(params AvenueEnd[] ends)
        {
            var kept = FindTurns(ends).Select(turn => Find(turn.From, turn.To)).ToArray();
            foreach (var lane in _lanes.Except(kept).ToArray()) RemoveLane(lane);
            ConnectLanes(ends);
        }

        private (Lane From, Lane To)[] FindTurns(AvenueEnd[] ends) =>
            ends.SelectMany(end => new TurnRule(end, ends, Through, Narrow).Turns).ToArray();

        /// <summary>
        /// Adds a lane from the end of one that comes in to the start of one that leaves. Between both parts of a lane
        /// with an Opening it goes on along the Spine.
        /// </summary>
        public Lane AddLane(Lane from, Lane to)
        {
            ThrowIfDisposed();
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            if (from.IsRemoved || from.Avenue == null || FindEnd(from.End) is not { } start
                || !start.Inbound.Contains(from))
                throw new ArgumentException("The lane does not come in at an end of an Avenue.", nameof(from));
            if (to.IsRemoved || to.Avenue == null || FindEnd(to.Start) is not { } end || !end.Outbound.Contains(to))
                throw new ArgumentException("The lane does not leave from an end of an Avenue.", nameof(to));
            if (Find(from, to) != null) throw new InvalidOperationException("The lanes are connected already.");

            var isStraightOn = start.Opening?.Gaps.Any(gap => gap.End == from.End && gap.Start == to.Start) == true;
            var shaper = isStraightOn ? null : CreateShaper(start, end);
            var spine = start.Avenue.Spine;
            var entry = shaper?.CreateEntry() ?? spine.CreateEntry(spine.GetPlace(from.End), spine.GetPlace(to.Start));
            if (shaper != null) entry.Values[ShaperValues.TargetSegmentLength] = LaneWay.HingeGap;
            var lane = new Lane(this, from.End, to.Start, from.Width, entry);
            if (shaper != null) _shapers.Add(lane, shaper);
            _lanes.Add(lane);
            Version++;

            return lane;
        }

        public void RemoveLane(Lane lane)
        {
            if (lane == null) throw new ArgumentNullException(nameof(lane));
            if (!_lanes.Contains(lane))
                throw new ArgumentException("The lane is not one of the Junction.", nameof(lane));
            Drop(lane);
        }

        internal void Drop(Lane lane)
        {
            _lanes.Remove(lane);
            _guides.Remove(lane);
            lane.Dispose();
            if (_shapers.Remove(lane, out var shaper)) shaper.Dispose();
            Version++;
        }

        private Lane Find(Lane from, Lane to) =>
            _lanes.Find(lane => lane.Start == from.End && lane.End == to.Start);

        // Leaves an end straight on and arrives at another one straight on.
        internal static JoinShaper CreateShaper(AvenueEnd from, AvenueEnd to)
        {
            return new JoinShaper(from.Line, GetSide(from), to.Line, GetSide(to));

            static ConnectionSide GetSide(AvenueEnd end) =>
                end.Side == SpineSide.Start ? ConnectionSide.From : ConnectionSide.To;
        }

        // Ends
        // The Avenue at a Node, if an end of it lies there.
        private static AvenueEnd? FindEnd(Node node)
        {
            foreach (var avenue in Lane.FindAt(node).Select(lane => lane.Avenue).Where(avenue => avenue != null))
            {
                var along = avenue.Spine.GetPlace(node).Along;
                if (along == 0f) return avenue.GetEnd(SpineSide.Start);
                if (along == avenue.Spine.Length) return avenue.GetEnd(SpineSide.End);
                if (avenue.FindOpening(node) is { } opening)
                    return opening.GetEnd(
                        opening.Side ?? (along == opening.From ? SpineSide.End : SpineSide.Start));
            }

            return null;
        }

        // Guides
        /// <summary>
        /// Paints a dashed line along the left side of a lane, such as for a left turn.
        /// </summary>
        public void AddGuide(Lane lane)
        {
            if (lane == null) throw new ArgumentNullException(nameof(lane));
            if (!_lanes.Contains(lane))
                throw new ArgumentException("The lane is not one of the Junction.", nameof(lane));
            if (_guides.Contains(lane)) throw new InvalidOperationException("The lane has a guide already.");
            _guides.Add(lane);
            Version++;
        }

        public void RemoveGuide(Lane lane)
        {
            if (!_guides.Remove(lane)) throw new ArgumentException("The lane has no guide.", nameof(lane));
            Version++;
        }

        // Lifetime
        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Junction));
        }

        /// <summary>
        /// Ends the Junction with its lanes. The Avenues stay.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            foreach (var lane in _lanes.ToArray()) RemoveLane(lane);
            IsDisposed = true;
        }
    }
}
