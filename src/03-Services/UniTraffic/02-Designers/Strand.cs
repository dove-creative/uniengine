using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    // Lanes of one Avenue that go on into each other, as one way in the order of the Spine.
    internal class Strand
    {
        // Front
        public LaneDirection Direction { get; }
        public float Width { get; }
        public float From => _ways[0].From.Along;
        public float To => _ways[_ways.Count - 1].To.Along;
        // Where the lanes start and end.
        public IEnumerable<float> Places => _ways.Select(way => way.From.Along).Append(To);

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
            var (first, last) = (lanes[0], lanes[lanes.Count - 1]);
            _goesOnAtStart = avenue.GoesOn(first, Direction == LaneDirection.Forward ? first.Start : first.End);
            _goesOnAtEnd = avenue.GoesOn(last, Direction == LaneDirection.Forward ? last.End : last.Start);
        }

        public static Strand[] Find(Avenue avenue)
        {
            var strands = new List<Strand>();

            foreach (var lane in avenue.Lanes)
            {
                if (GetBeside(lane, SpineSide.Start) != null) continue;
                var lanes = new List<Lane>();
                for (var next = lane; next != null; next = GetBeside(next, SpineSide.End)) lanes.Add(next);
                strands.Add(new Strand(avenue, lanes));
            }

            return strands.ToArray();

            Lane GetBeside(Lane lane, SpineSide side) =>
                ((side == SpineSide.End) == (avenue.GetDirection(lane) == LaneDirection.Forward)
                    ? lane.Next : lane.Previous).FirstOrDefault(other => other.Avenue == avenue);
        }

        public bool GoesOn(SpineSide side) => side == SpineSide.Start ? _goesOnAtStart : _goesOnAtEnd;
        public float GetPlace(SpineSide side) => side == SpineSide.Start ? From : To;
        public float GetOffset(float along) => FindWay(along).GetSide(along);
        public bool IsMovingOver(float along) => FindWay(along).IsMovingOver;

        private LaneWay FindWay(float along)
        {
            foreach (var way in _ways)
                if (along <= way.To.Along) return way;
            return _ways[_ways.Count - 1];
        }
    }
}
