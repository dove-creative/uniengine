using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// An end of a road that lies at a junction.
    /// </summary>
    public class Arm
    {
        // Front
        public Junction Junction { get; }
        public Road Road { get; }
        /// <summary>
        /// The end of the road that lies here.
        /// </summary>
        public RoadSide Side { get; }
        /// <summary>
        /// The direction in which the road lies, seen from the junction, in degrees and counterclockwise.
        /// </summary>
        public float Angle { get; }
        /// <summary>
        /// The lanes on which vehicles come into the junction, from the rightmost one for their drivers. They are found
        /// again on each call, so that edits to the road show.
        /// </summary>
        public IReadOnlyList<Piece> Inbound =>
            GetLanes(Side == RoadSide.End ? LaneDirection.Forward : LaneDirection.Backward);
        /// <summary>
        /// The lanes on which vehicles leave the junction, from the rightmost one for their drivers.
        /// </summary>
        public IReadOnlyList<Piece> Outbound =>
            GetLanes(Side == RoadSide.End ? LaneDirection.Backward : LaneDirection.Forward);


        // Content
        internal Arm(Junction junction, Road road, RoadSide side, float angle) =>
            (Junction, Road, Side, Angle) = (junction, road, side, angle);

        private IReadOnlyList<Piece> GetLanes(LaneDirection direction)
        {
            var lanes = Road.GetEnd(Side).Select(cell => cell.Left)
                .Where(piece => piece.Kind == PieceKind.Lane && piece.Direction == direction);
            return (direction == LaneDirection.Forward ? lanes.Reverse() : lanes).ToArray();
        }
    }
}
