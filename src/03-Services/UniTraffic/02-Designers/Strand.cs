using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    // Lanes of one Avenue that go on into each other, as one way in the order of the Spine. An Opening does not end it.
    internal class Strand
    {
        // Front
        public LaneDirection Direction { get; }
        public float Width { get; }
        public float From => _ways[0].From.Along;
        public float To => _ways[_ways.Count - 1].To.Along;
        // Where the lanes start and end.
        public IEnumerable<float> Places => _ways.SelectMany(way => new[] { way.From.Along, way.To.Along }).Distinct();
        // The parts that a Junction has.
        public IReadOnlyList<(float From, float To)> Gaps { get; }

        // Internal
        private readonly List<LaneWay> _ways;
        // Whether it goes on in another Avenue.
        private readonly bool _goesOnAtStart;
        private readonly bool _goesOnAtEnd;


        // Content
        private Strand(Avenue avenue, List<Lane> lanes)
        {
            Direction = avenue.GetDirection(lanes[0]);
            Width = lanes[0].Width;
            _ways = lanes.Select(avenue.GetWay).ToList();
            Gaps = _ways.Zip(_ways.Skip(1), (way, next) => (From: way.To.Along, To: next.From.Along))
                .Where(gap => gap.To > gap.From).ToArray();
            var (first, last) = (lanes[0], lanes[lanes.Count - 1]);
            _goesOnAtStart = GoesOn(first, Direction == LaneDirection.Forward ? first.Start : first.End);
            _goesOnAtEnd = GoesOn(last, Direction == LaneDirection.Forward ? last.End : last.Start);

            // Through a Junction beside the other lanes as well.
            bool GoesOn(Lane lane, Node node) => avenue.GoesOn(lane, node) || avenue.FindOpening(node) != null;
        }

        public static Strand[] Find(Avenue avenue)
        {
            var strands = new List<Strand>();
            var gaps = avenue.Openings.SelectMany(opening => opening.Lanes)
                .Where(gap => gap.Before != null && gap.Behind != null).ToArray();

            foreach (var lane in avenue.Lanes)
            {
                if (GetBeside(lane, SpineSide.Start) != null) continue;
                var lanes = new List<Lane>();
                for (var next = lane; next != null; next = GetBeside(next, SpineSide.End)) lanes.Add(next);
                strands.Add(new Strand(avenue, lanes));
            }

            return strands.ToArray();

            Lane GetBeside(Lane lane, SpineSide side)
            {
                var isNext = (side == SpineSide.End) == (avenue.GetDirection(lane) == LaneDirection.Forward);
                return (isNext ? lane.Next : lane.Previous).FirstOrDefault(other => other.Avenue == avenue)
                    ?? (isNext ? gaps.FirstOrDefault(gap => gap.Before == lane).Behind
                        : gaps.FirstOrDefault(gap => gap.Behind == lane).Before);
            }
        }

        public bool GoesOn(SpineSide side) => side == SpineSide.Start ? _goesOnAtStart : _goesOnAtEnd;
        public float GetPlace(SpineSide side) => side == SpineSide.Start ? From : To;
        public float GetOffset(float along) => FindWay(along).GetSide(along);
        public bool IsOpen(float along) => Gaps.Any(gap => gap.From < along && along < gap.To);
        public bool IsMovingOver(float along) => FindWay(along).IsMovingOver;

        private LaneWay FindWay(float along)
        {
            foreach (var way in _ways)
                if (along <= way.To.Along) return way;
            return _ways[_ways.Count - 1];
        }
    }
}
