using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.UniTraffic
{
    // The roads of a Brush between their points, as they are or as they would be after a change. A point that is not
    // there yet is null, and there is only one of them.
    internal class BrushPlan
    {
        // Front
        // What is left of a road between two Junctions.
        public const float MinLength = 1f;
        private const float LengthTolerance = 0.0001f;

        // Internal
        private readonly List<Stroke> _strokes = new();

        // Why the roads at some points cannot be like this. Two of them are too near to each other at the Point, or the
        // Road is shorter than its corners need.
        public readonly struct Fault
        {
            // Null for a road that is long enough, but too near to another one.
            public readonly Stroke? Road;
            public readonly INode<Vector2> Point;
            public readonly float Needed;

            public Fault(INode<Vector2> point) => (Road, Point, Needed) = (null, point, 0f);
            public Fault(Stroke road, float needed) => (Road, Point, Needed) = (road, null, needed);
        }

        // A road between two points.
        public readonly struct Stroke
        {
            // Front
            // Null for one that is not there yet.
            public readonly BrushRoad Road;
            // Null for one that is only thought of.
            public readonly RoadLine Line;
            public readonly INode<Vector2> From;
            public readonly INode<Vector2> To;
            public readonly Vector2 Way;

            // Internal
            private readonly Template _template;


            // Content
            public Stroke(BrushRoad road, INode<Vector2> from, INode<Vector2> to, Vector2 way) :
                this(from, to, way, null, road.Line) => Road = road;
            public Stroke(
                INode<Vector2> from, INode<Vector2> to, Vector2 way, Template template, RoadLine line = null) =>
                (Road, Line, From, To, Way, _template) = (null, line, from, to, way, template);

            public BrushArm GetArm(SpineSide side) => Road != null
                ? new BrushArm(Road.Avenue.GetEnd(side), Way)
                : new BrushArm(_template, side, Way);
        }


        // Content --------------------
        // As if one point lay somewhere else.
        public BrushPlan(IEnumerable<BrushRoad> roads, INode<Vector2> moved = null, Vector2 position = default)
        {
            _strokes.AddRange(roads.Select(road =>
                new Stroke(road, road.From, road.To, GetPlace(road.To) - GetPlace(road.From))));

            Vector2 GetPlace(INode<Vector2> point) => point == moved ? position : point.Position;
        }

        // Of what the lines are now, whether there are roads on them already or not.
        public BrushPlan(IEnumerable<RoadLine> lines)
        {
            foreach (var line in lines)
            {
                var (from, to) = (line.From, line.To);
                var way = to.Position - from.Position;
                _strokes.Add(line.Road != null
                    ? new Stroke(line.Road, from, to, way) : new Stroke(from, to, way, line.Template, line));
            }
        }

        // Changes
        public void Add(INode<Vector2> from, INode<Vector2> to, Vector2 way, Template template) =>
            _strokes.Add(new Stroke(from, to, way, template));

        // Both halves have the same lanes as the whole road.
        public void Divide(BrushRoad road, INode<Vector2> point, Vector2 position)
        {
            var index = _strokes.FindIndex(stroke => stroke.Road == road);
            _strokes[index] = new Stroke(road, road.From, point, position - road.From.Position);
            _strokes.Insert(index + 1, new Stroke(road, point, road.To, road.To.Position - position));
        }

        // Points --------------------
        public (Stroke Stroke, SpineSide Side)[] FindEnds(INode<Vector2> point) => _strokes
            .Where(stroke => stroke.From == point || stroke.To == point)
            .Select(stroke => (stroke, stroke.From == point ? SpineSide.Start : SpineSide.End)).ToArray();

        // The cuts are in the order of the ends. Null when two roads lie too near to each other.
        public BrushJoin FindJoin(INode<Vector2> point) =>
            BrushJoin.Find(FindEnds(point).Select(end => end.Stroke.GetArm(end.Side)).ToArray());

        // How much of a road is left out at one of its ends. Where others were taken away it can be less than its
        // corners need.
        public float FindCut(RoadLine line, SpineSide side)
        {
            var other = side == SpineSide.Start ? SpineSide.End : SpineSide.Start;
            var room = (line.To.Position - line.From.Position).Length() - FindCut(other) - MinLength;
            return Math.Max(0f, Math.Min(FindCut(side), room));

            float FindCut(SpineSide side)
            {
                var point = side == SpineSide.Start ? line.From : line.To;
                var index = Array.FindIndex(FindEnds(point), end => end.Stroke.Line == line && end.Side == side);
                return FindJoin(point)?.Cuts[index] ?? 0f;
            }
        }

        // Whether the roads at some points do not lie too near to each other, and are long enough.
        public bool Fits(IReadOnlyCollection<INode<Vector2>> points) => FindFault(points) == null;

        public Fault? FindFault(IReadOnlyCollection<INode<Vector2>> points)
        {
            var strokes = _strokes
                .Where(stroke => points.Contains(stroke.From) || points.Contains(stroke.To)).ToArray();
            var joins = strokes.SelectMany(stroke => new[] { stroke.From, stroke.To }).Distinct()
                .Select(point => (Point: point, Ends: FindEnds(point), Join: FindJoin(point))).ToArray();
            foreach (var (point, _, join) in joins)
                if (join == null) return new Fault(point);

            // What each end gives, and how much it needs besides.
            var ends = joins.SelectMany(each => each.Ends.Zip(each.Join.Cuts, (end, cut) =>
                (end.Stroke, Cut: cut, each.Join.Remainder)));
            foreach (var road in ends.GroupBy(end => (end.Stroke.From, end.Stroke.To, end.Stroke.Way))
                .Where(road => road.Count() == 2))
            {
                var needed = road.Sum(end => end.Cut) + Math.Max(MinLength, road.Max(end => end.Remainder));
                if (!(road.Key.Way.Length() >= needed - LengthTolerance)) return new Fault(road.First().Stroke, needed);
            }

            return null;
        }
    }
}
