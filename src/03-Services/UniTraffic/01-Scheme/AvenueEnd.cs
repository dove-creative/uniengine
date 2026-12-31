using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// One of both ends of an Avenue or of an Opening in it, as it is seen from a Junction there. The lanes are found
    /// again on each call, so that edits show.
    /// </summary>
    public readonly struct AvenueEnd : IEquatable<AvenueEnd>
    {
        // Front --------------------
        public Avenue Avenue { get; }
        public SpineSide Side { get; }
        /// <summary>
        /// The direction in which the Avenue lies, seen from this end, in degrees and counterclockwise.
        /// </summary>
        public float Angle => UniMath.Rotation(Vector2.Zero, Side == SpineSide.Start
            ? Avenue.Spine.GetDirection(Along) : -Avenue.Spine.GetDirection(Along));

        // Lanes
        /// <summary>
        /// The lanes on which vehicles arrive here, from the rightmost one for their drivers. Those that go on into
        /// another Avenue are left out.
        /// </summary>
        public IReadOnlyList<Lane> Inbound => GetLanes(true);
        /// <summary>
        /// The lanes on which vehicles leave from here, from the rightmost one for their drivers.
        /// </summary>
        public IReadOnlyList<Lane> Outbound => GetLanes(false);

        // Internal
        // It ends there, or starts.
        internal IReadOnlySegment<Vector2, float> Line => Opening?.GetLine(Side) ?? Avenue.Spine.Line;
        // Null for an end of the whole Avenue. Otherwise it is only that of the lanes there.
        internal Opening Opening { get; }
        internal float Along => Opening != null ? Side == SpineSide.End ? Opening.From : Opening.To
            : Side == SpineSide.Start ? 0f : Avenue.Spine.Length;


        // Content
        public AvenueEnd(Avenue avenue, SpineSide side) =>
            (Avenue, Side, Opening) = (avenue ?? throw new ArgumentNullException(nameof(avenue)), side, null);

        internal AvenueEnd(Opening opening, SpineSide side) => (Avenue, Side, Opening) = (opening.Avenue, side, opening);

        private IReadOnlyList<Lane> GetLanes(bool isInbound)
        {
            var (spine, along, isForward) = (Avenue.Spine, Along, isInbound == (Side == SpineSide.End));
            var there = Opening == null ? Avenue.Lanes
                : Opening.Lanes.SelectMany(pair => new[] { pair.Before, pair.Behind }).Where(lane => lane != null);
            var lanes = there
                .Where(lane => spine.GetPlace(isInbound ? lane.End : lane.Start).Along == along
                    && (isInbound ? lane.Next : lane.Previous).All(other => other.Avenue == null))
                .OrderBy(lane => spine.GetPlace(isInbound ? lane.End : lane.Start).Side);
            return (isForward ? lanes.Reverse() : lanes).ToArray();
        }

        public bool Equals(AvenueEnd other) => Avenue == other.Avenue && Side == other.Side
            && Opening == other.Opening;
        public override bool Equals(object obj) => obj is AvenueEnd other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Avenue, Side, Opening);
        public static bool operator ==(AvenueEnd one, AvenueEnd other) => one.Equals(other);
        public static bool operator !=(AvenueEnd one, AvenueEnd other) => !one.Equals(other);
    }
}
