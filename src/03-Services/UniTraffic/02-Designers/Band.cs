using System;
using System.Collections.Generic;

namespace BlackThunder.UniTraffic
{
    internal enum BandKind
    {
        Lane,
        // What is left of a lane before its start or behind its end.
        Closing,
        // Pavement that belongs to no lane.
        Hatch,
        // A lane that goes on in another Avenue.
        Gone,
    }

    // A part of the way across an Avenue. Next to each other they fill it without a gap.
    internal readonly struct Band : IEquatable<Band>
    {
        // Front
        public BandKind Kind { get; }
        // For a hatching it means nothing.
        public LaneDirection Direction { get; }
        // Whether a Junction has this part of the lane. Nobody changes from there into the lane beside it.
        public bool IsOpen { get; }


        // Content
        public Band(BandKind kind, LaneDirection direction = default, bool isOpen = false) =>
            (Kind, Direction, IsOpen) = (kind, direction, isOpen);

        // What is painted between two bands, or at the outer side of one. Pavement that just ends has no lines inside.
        public static RoadMaterial? GetLine(IReadOnlyList<Band> bands, int index)
        {
            if (index == 0 || index == bands.Count) return RoadMaterial.White;

            var (left, right) = (bands[index - 1], bands[index]);
            if (left.Kind == BandKind.Hatch) return GetSolid(GetHatch(bands, index - 1));
            if (right.Kind == BandKind.Hatch) return GetSolid(GetHatch(bands, index));
            if (left.Direction != right.Direction) return RoadMaterial.Yellow;
            if (left.IsOpen != right.IsOpen) return RoadMaterial.White;
            return left.Kind == BandKind.Closing && right.Kind == BandKind.Closing ? null : RoadMaterial.WhiteDashed;
        }

        // A hatching always lies between two others.
        public static RoadMaterial GetHatch(IReadOnlyList<Band> bands, int index) =>
            GetHatch(bands[index - 1].Direction == bands[index + 1].Direction);

        public static RoadMaterial GetHatch(bool isSameWay) =>
            isSameWay ? RoadMaterial.WhiteHatch : RoadMaterial.YellowHatch;

        // The lines along a hatching.
        public static RoadMaterial GetSolid(RoadMaterial hatch) =>
            hatch == RoadMaterial.WhiteHatch ? RoadMaterial.White : RoadMaterial.Yellow;

        public bool Equals(Band other) => Kind == other.Kind && Direction == other.Direction
            && IsOpen == other.IsOpen;
        public override bool Equals(object obj) => obj is Band other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Kind, Direction, IsOpen);
    }
}
