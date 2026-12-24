using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    // A road as it is seen from the point where it meets another one. It may only be a kind of road that is not drawn
    // yet.
    internal readonly struct BrushArm
    {
        // Front
        // From the point to the other end of the road.
        public Vector2 Way { get; }
        public IReadOnlyList<Track> Tracks { get; }
        // How far the pavement lies to the right at both sides.
        public float Left { get; }
        public float Right { get; }
        public float Reach => Math.Max(MathF.Abs(Left), MathF.Abs(Right));

        // A lane at the point.
        public readonly struct Track
        {
            // To the right of the way.
            public readonly float Side;
            public readonly bool IsLeaving;
            public readonly float Width;
            // Null for a lane that is not there yet.
            public readonly Node Node;

            public Track(float side, bool isLeaving, float width, Node node = null) =>
                (Side, IsLeaving, Width, Node) = (side, isLeaving, width, node);
        }

        // Internal
        private const float SideTolerance = 0.001f;


        // Content
        // The way leads along the line of the road.
        public BrushArm(Template template, SpineSide side, Vector2 way) : this(side, way, template.Shoulder,
            template.Lanes.Select(lane => new Track(lane.DeltaPosition,
                (side == SpineSide.Start) == (lane.Direction == LaneDirection.Forward), lane.Width)))
        { }

        public BrushArm(AvenueEnd end, Vector2 way) : this(end.Side, way, end.Avenue.Shoulder,
            end.Avenue.Lanes.SelectMany(lane => new[] { lane.Start, lane.End }.Select(node => (Lane: lane, Node: node)))
                .Select(each => (each.Lane, each.Node, Place: end.Avenue.Spine.GetPlace(each.Node)))
                .Where(each => each.Place.Along == end.Along).Select(each => new Track(
                    each.Place.Side, each.Node == each.Lane.Start, each.Lane.Width, each.Node)))
        { }

        private BrushArm(SpineSide side, Vector2 way, float shoulder, IEnumerable<Track> tracks)
        {
            var sign = side == SpineSide.Start ? 1f : -1f;
            Way = way * sign;
            Tracks = tracks.Select(track => new Track(track.Side * sign, track.IsLeaving, track.Width, track.Node))
                .ToArray();
            Left = Tracks.Select(track => track.Side - track.Width / 2f).DefaultIfEmpty().Min() - shoulder;
            Right = Tracks.Select(track => track.Side + track.Width / 2f).DefaultIfEmpty().Max() + shoulder;
        }

        // Lanes that go right on into each other when both roads lie in one line.
        public IEnumerable<(Track Own, Track Other)> FindPairs(BrushArm other) => Tracks.SelectMany(own => other.Tracks
            .Where(track => track.IsLeaving != own.IsLeaving && track.Width == own.Width
                && MathF.Abs(track.Side + own.Side) < SideTolerance)
            .Take(1).Select(track => (own, track)));

        // Whether vehicles that come from here can go on there.
        public bool LeadsTo(BrushArm other) =>
            Tracks.Any(track => !track.IsLeaving) && other.Tracks.Any(track => track.IsLeaving);
    }
}
