namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A way for vehicles across a junction, from a lane that comes in to one that leaves. When the roads are edited,
    /// it stays with its lanes.
    /// </summary>
    public class LaneLink
    {
        // Front
        public Arm FromArm { get; }
        public Arm ToArm { get; }
        /// <summary>
        /// The end of the lane that comes in.
        /// </summary>
        public Piece From { get; internal set; }
        /// <summary>
        /// The end of the lane that leaves.
        /// </summary>
        public Piece To { get; internal set; }


        // Content
        internal LaneLink(Arm fromArm, Piece from, Arm toArm, Piece to) =>
            (FromArm, From, ToArm, To) = (fromArm, from, toArm, to);
    }
}
