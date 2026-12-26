using System;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// What the pointer would take hold of. Where it is alone decides what comes of a click or a drag.
    /// </summary>
    public enum TdlHandle { None, Ground, Spine, Lanes, NewLane, Shoulder }

    /// <summary>
    /// A part of a road that can be taken hold of, besides its Spine and its points: a lane, the place beside the
    /// pavement where another lane would lie, or the outer edge of a shoulder.
    /// </summary>
    public class RoadHandle
    {
        // Front
        public TdlHandle Kind { get; }
        public Avenue Avenue { get; }
        /// <summary>
        /// The lane, and where along its road. Null for the other kinds.
        /// </summary>
        public LanePick Lane { get; }
        /// <summary>
        /// On which side of the Spine it lies. It has no meaning for a lane.
        /// </summary>
        public bool IsRight { get; }


        // Content
        private RoadHandle(TdlHandle kind, Avenue avenue, LanePick lane, bool isRight) =>
            (Kind, Avenue, Lane, IsRight) = (
                kind, avenue ?? throw new ArgumentNullException(nameof(avenue)), lane, isRight);

        public static RoadHandle OfLane(LanePick lane)
        {
            if (lane == null) throw new ArgumentNullException(nameof(lane));
            if (lane.Lanes.Count != 1) throw new ArgumentException("Lanes are taken one by one.", nameof(lane));

            return new RoadHandle(TdlHandle.Lanes, lane.Avenue, lane, false);
        }

        public static RoadHandle OfNewLane(Avenue avenue, bool isRight) =>
            new(TdlHandle.NewLane, avenue, null, isRight);

        public static RoadHandle OfShoulder(Avenue avenue, bool isRight) =>
            new(TdlHandle.Shoulder, avenue, null, isRight);
    }
}
