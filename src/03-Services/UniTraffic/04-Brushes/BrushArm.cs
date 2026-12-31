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
        // Front --------------------
        // From where the road starts to its other end.
        public Vector2 Way { get; }
        public IReadOnlyList<Track> Tracks { get; }
        // How far the pavement lies to the right of the point at both sides.
        public float Left { get; }
        public float Right { get; }
        public float Reach => Math.Max(MathF.Abs(Left), MathF.Abs(Right));
        // How far ahead of the point the road starts. Only one that branches off does not start there.
        public float Lead { get; }
        // How far beside the point it starts, to the right of its own way.
        public float Beside { get; }
        // From where the road starts, to find how it goes on from there.
        public BrushRail Rail { get; }
        // How far it starts to the right of the road that it branches off, as that one is seen from the point.
        public float Shift { get; }

        // A lane at the point.
        public readonly struct Track
        {
            // To the right of the way.
            public readonly float Side;
            public readonly bool IsLeaving;
            public readonly float Width;
            // Null for one that is not there yet.
            public readonly Lane Lane;
            public Node Node => Lane == null ? null : IsLeaving ? Lane.Start : Lane.End;

            public Track(float side, bool isLeaving, float width, Lane lane = null) =>
                (Side, IsLeaving, Width, Lane) = (side, isLeaving, width, lane);
        }

        // Internal
        private const float SideTolerance = 0.001f;


        // Content --------------------
        // The way leads along the line of the road, and the offset from the point to its start.
        public BrushArm(Template template, SpineSide side, RoadShape shape, Vector2 offset = default, float shift = 0f) :
            this(side, shape, offset, shift, template.Shoulder, template.Lanes.Select(lane => new Track(
                lane.DeltaPosition, (side == SpineSide.Start) == (lane.Direction == LaneDirection.Forward),
                lane.Width)))
        { }

        public BrushArm(AvenueEnd end, RoadShape shape, Vector2 offset = default, float shift = 0f) :
            this(end.Side, shape, offset, shift, end.Avenue.Shoulder, end.Avenue.Lanes
                .SelectMany(lane => new[] { (Lane: lane, Node: lane.Start), (Lane: lane, Node: lane.End) })
                .Select(each => (each.Lane, each.Node, Place: end.Avenue.Spine.GetPlace(each.Node)))
                .Where(each => each.Place.Along == end.Along).Select(each => new Track(
                    each.Place.Side, each.Node == each.Lane.Start, each.Lane.Width, each.Lane)))
        { }

        private BrushArm(
            SpineSide side, RoadShape shape, Vector2 offset, float shift, float shoulder, IEnumerable<Track> tracks)
        {
            var sign = side == SpineSide.Start ? 1f : -1f;
            (Way, Shift, Rail) = (shape.GetWay(side) * sign, shift, new BrushRail(shape, side));
            Tracks = tracks.Select(track => new Track(track.Side * sign, track.IsLeaving, track.Width, track.Lane))
                .ToArray();

            var direction = offset == default ? default : Vector2.Normalize(Way);
            Lead = Vector2.Dot(offset, direction);
            Beside = Vector2.Dot(offset, new Vector2(direction.Y, -direction.X));
            Left = Beside + Tracks.Select(track => track.Side - track.Width / 2f).DefaultIfEmpty().Min() - shoulder;
            Right = Beside + Tracks.Select(track => track.Side + track.Width / 2f).DefaultIfEmpty().Max() + shoulder;
        }

        // Lanes that go right on into each other, when both roads lie in one line or when one branches off the other.
        public IEnumerable<(Track Own, Track Other)> FindPairs(BrushArm other)
        {
            var shift = Shift + other.Shift;
            return Tracks.SelectMany(own => other.Tracks
                .Where(track => track.IsLeaving != own.IsLeaving && track.Width == own.Width
                    && MathF.Abs(track.Side + own.Side - shift) < SideTolerance)
                .Take(1).Select(track => (own, track)));
        }

        // For a road that branches off another one between both ends of it: the lanes of that one which lie between its
        // own ones and the side to which it leads. They go on into the nearest lane of the branch as well, so that no
        // vehicle has to change lanes before. Empty when one of them goes the other way, which cannot be crossed.
        public IEnumerable<(Track Own, Track Other)> FindOuterPairs(BrushArm source)
        {
            var isRight = Vector2.Dot(Way, new Vector2(source.Way.Y, -source.Way.X)) > 0f;
            var pairs = FindPairs(source).OrderBy(pair => isRight ? -pair.Other.Side : pair.Other.Side).ToArray();
            if (pairs.Length == 0) return pairs;

            var (own, last) = pairs[0];
            var outer = source.Tracks
                .Where(track => isRight ? track.Side > last.Side : track.Side < last.Side).ToArray();
            return outer.Any(track => track.IsLeaving != last.IsLeaving)
                ? Array.Empty<(Track, Track)>() : outer.Select(track => (own, track)).ToArray();
        }

        // Whether vehicles that come from here can go on there.
        public bool LeadsTo(BrushArm other) =>
            Tracks.Any(track => !track.IsLeaving) && other.Tracks.Any(track => track.IsLeaving);
    }
}
