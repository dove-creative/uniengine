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

        // Internal
        private readonly List<Stroke> _strokes;

        // A road between two points.
        public readonly struct Stroke
        {
            // Front
            // Null for one that is not there yet.
            public readonly BrushRoad Road;
            public readonly INode<Vector2> From;
            public readonly INode<Vector2> To;
            public readonly Vector2 Way;

            // Internal
            private readonly Template _template;


            // Content
            public Stroke(BrushRoad road, INode<Vector2> from, INode<Vector2> to, Vector2 way) :
                this(from, to, way, null) => Road = road;
            public Stroke(INode<Vector2> from, INode<Vector2> to, Vector2 way, Template template) =>
                (Road, From, To, Way, _template) = (null, from, to, way, template);

            public BrushArm GetArm(SpineSide side) => Road != null
                ? new BrushArm(Road.Avenue.GetEnd(side), Way)
                : new BrushArm(_template, side, Way);
        }


        // Content --------------------
        // As if one point lay somewhere else.
        public BrushPlan(IEnumerable<BrushRoad> roads, INode<Vector2> moved = null, Vector2 position = default)
        {
            _strokes = roads.Select(road =>
                new Stroke(road, road.From, road.To, GetPlace(road.To) - GetPlace(road.From))).ToList();

            Vector2 GetPlace(INode<Vector2> point) => point == moved ? position : point.Position;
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

        // Whether the roads at some points do not turn too far, and are long enough.
        public bool Fits(IReadOnlyCollection<INode<Vector2>> points)
        {
            var strokes = _strokes
                .Where(stroke => points.Contains(stroke.From) || points.Contains(stroke.To)).ToArray();
            var joins = strokes.SelectMany(stroke => new[] { stroke.From, stroke.To }).Distinct()
                .Select(point => (Point: point, Ends: FindEnds(point), Join: FindJoin(point))).ToArray();
            if (joins.Any(each => each.Join == null || each.Join.IsSharp && points.Contains(each.Point)))
                return false;

            // What each end gives, and how much it needs besides.
            var ends = joins.SelectMany(each => each.Ends.Zip(each.Join.Cuts, (end, cut) =>
                (end.Stroke.From, end.Stroke.To, end.Stroke.Way, Cut: cut, each.Join.Remainder)));
            return ends.GroupBy(end => (end.From, end.To, end.Way)).Where(road => road.Count() == 2).All(road =>
                road.Key.Way.Length() - road.Sum(end => end.Cut)
                    >= Math.Max(MinLength, road.Max(end => end.Remainder)));
        }
    }
}
