using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using IReadOnlySegment = BlackThunder.GeoSystem.Geometry.Planar.IReadOnlySegment;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Where a Junction has to do with some outer lanes of an Avenue, and all others go on beside it. Either each of the
    /// lanes ends on one side of the Opening and starts again on the other one, such as where a ramp comes to them, and
    /// the ground is still that of the Avenue. Or the lanes only end or start there, and go on in another Avenue.
    /// </summary>
    public class Opening
    {
        // Front --------------------
        public Avenue Avenue { get; }
        /// <summary>
        /// Where it lies along the Spine.
        /// </summary>
        public float From { get; private set; }
        public float To { get; private set; }
        /// <summary>
        /// Whether it reaches to the right side of the Avenue, seen along the Spine. Otherwise it is the left one.
        /// </summary>
        public bool IsRight => Avenue.FindOutside(this) != false;
        /// <summary>
        /// The only side on which the lanes are, or null when they go on.
        /// </summary>
        public SpineSide? Side { get; }
        /// <summary>
        /// For each lane, from the left to the right, the part whose vehicles come to the Opening and the one on which
        /// they go on. One of both is null where there is none.
        /// </summary>
        public IReadOnlyList<(Lane Before, Lane Behind)> Lanes => Gaps
            .Select(gap => (Before: Find(gap.End), Behind: Find(gap.Start)))
            .Where(pair => pair.Before != null || pair.Behind != null).ToArray();

        // Internal
        // Where a lane ends, and where it starts again, as far as it does. Other lanes can go on from the same parts later.
        internal readonly struct Gap
        {
            public readonly Node End;
            public readonly Node Start;

            public Gap(Node end, Node start) => (End, Start) = (end, start);
        }

        internal IReadOnlyList<Gap> Gaps { get; }
        // The line of the Avenue up to the Opening, and from there on. The lanes of the Junction leave straight on.
        private readonly SegmentPin[] _pins;
        private readonly Clip[] _lines;

        internal IEnumerable<Node> Nodes =>
            Gaps.SelectMany(gap => new[] { gap.End, gap.Start }).Where(node => node != null);


        // Content --------------------
        internal Opening(
            Avenue avenue, float from, float to, IReadOnlyList<Gap> gaps, SpineSide? side = null)
        {
            (Avenue, From, To, Gaps, Side) = (avenue, from, to, gaps, side);
            var line = (IReadOnlySegment)avenue.Spine.Line;
            _pins = new[]
            {
                new Location(0f), new Location(from), new Location(to),
                new Location(0f, LocationKind.Distance, false),
            }.Select(location => new SegmentPin(line, location)).ToArray();
            _lines = new[] { new Clip(_pins[0], _pins[1]), new Clip(_pins[2], _pins[3]) };
        }

        internal void Move(float from, float to)
        {
            (From, To) = (from, to);
            (_pins[1].Location, _pins[2].Location) = (new Location(from), new Location(to));
        }

        // The end of this one lies at the Opening before it, and the start at the one behind it.
        internal IReadOnlySegment<Vector2, float> GetLine(SpineSide side) => _lines[side == SpineSide.End ? 0 : 1];

        /// <summary>
        /// One of both sides, to put it to a Junction: the end of what lies before it along the Spine, or the start of
        /// what lies behind it.
        /// </summary>
        public AvenueEnd GetEnd(SpineSide side) => new(this, side);

        internal void Dispose()
        {
            foreach (var line in _lines) line.Dispose();
            foreach (var pin in _pins) pin.Dispose();
        }

        private Lane Find(Node node) => node == null ? null : Lane.FindAt(node).FirstOrDefault(lane => lane.Avenue == Avenue);
    }
}
