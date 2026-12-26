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

        // Why the roads at some points cannot be like this. Those at the Point do not go on into each other, or the
        // Road is shorter than its corners need.
        public readonly struct Fault
        {
            // None for a road that is too short.
            public readonly BrushFault Kind;
            public readonly INode<Vector2> Point;
            public readonly Stroke? Road;
            public readonly float Needed;

            public Fault(BrushFault kind, INode<Vector2> point) =>
                (Kind, Point, Road, Needed) = (kind, point, null, 0f);
            public Fault(Stroke road, float needed) =>
                (Kind, Point, Road, Needed) = (BrushFault.None, null, road, needed);
        }

        // A road between two points.
        public readonly struct Stroke
        {
            // Front
            // Null for one that is not there yet.
            public readonly BrushRoad Road;
            // Null for one that is only thought of.
            public readonly RoadLine Line;
            public readonly BrushEnd From;
            public readonly BrushEnd To;
            public readonly Vector2 FromPlace;
            public readonly Vector2 ToPlace;
            public Vector2 Way => ToPlace - FromPlace;

            // Internal
            // From the points to both places.
            private readonly Vector2 _fromOffset;
            private readonly Vector2 _toOffset;
            private readonly Template _template;


            // Content
            public Stroke(BrushRoad road, RoadLine line, Template template,
                (BrushEnd End, Vector2 Place, Vector2 Offset) from, (BrushEnd End, Vector2 Place, Vector2 Offset) to)
            {
                (Road, Line, _template) = (road, line, template);
                (From, FromPlace, _fromOffset) = from;
                (To, ToPlace, _toOffset) = to;
            }

            // Both parts have the same lanes as the whole road.
            public (Stroke Front, Stroke Back) Divide(INode<Vector2> point, Vector2 place)
            {
                var middle = (new BrushEnd(point), place, default(Vector2));
                return (new Stroke(Road, Line, _template, (From, FromPlace, _fromOffset), middle),
                    new Stroke(Road, Line, _template, middle, (To, ToPlace, _toOffset)));
            }

            // As if it had been drawn like that.
            public Stroke Apply(Template template) =>
                new(null, Line, template, (From, FromPlace, _fromOffset), (To, ToPlace, _toOffset));

            public BrushEnd GetEnd(SpineSide side) => side == SpineSide.Start ? From : To;

            public BrushArm GetArm(SpineSide side)
            {
                var end = GetEnd(side);
                var offset = side == SpineSide.Start ? _fromOffset : _toOffset;
                var shift = end.SourceSide == SpineSide.Start ? end.Side : -end.Side;
                return Road != null
                    ? new BrushArm(Road.Avenue.GetEnd(side), Way, offset, shift)
                    : new BrushArm(_template, side, Way, offset, shift);
            }
        }


        // Content --------------------
        // As if one point lay somewhere else. Those beside a road move along with it.
        public BrushPlan(
            IReadOnlyCollection<BrushRoad> roads, INode<Vector2> moved = null, Vector2 position = default)
        {
            var lines = roads.Select(road => road.Line).ToHashSet();
            _strokes.AddRange(roads.Select(road => new Stroke(
                road, road.Line, null, Read(road.From, lines, GetPlace), Read(road.To, lines, GetPlace))));

            Vector2 GetPlace(INode<Vector2> node) => node == moved ? position : BrushEnd.GetPlace(node, GetPlace);
        }

        // Of what the lines are now, whether there are roads on them already or not.
        public BrushPlan(IReadOnlyCollection<RoadLine> lines)
        {
            _strokes.AddRange(lines.Select(line => new Stroke(line.Road, line, line.Template,
                Read(new BrushEnd(line.From), lines, GetPlace), Read(new BrushEnd(line.To), lines, GetPlace))));

            static Vector2 GetPlace(INode<Vector2> node) => node.Position;
        }

        private static (BrushEnd, Vector2, Vector2) Read(
            BrushEnd end, IReadOnlyCollection<RoadLine> lines, Func<INode<Vector2>, Vector2> getPlace)
        {
            var place = getPlace(end.Node);
            if (end.IsBranch && !lines.Contains(end.Source)) end = end.GoAlone();
            return (end, place, end.IsBranch ? place - getPlace(end.Point) : default);
        }

        // Changes
        public void Add((BrushEnd End, Vector2 Place) from, (BrushEnd End, Vector2 Place) to, Template template)
        {
            _strokes.Add(new Stroke(null, null, template, Read(from), Read(to)));

            static (BrushEnd, Vector2, Vector2) Read((BrushEnd End, Vector2 Place) end) =>
                (end.End, end.Place, end.End.IsBranch ? end.Place - end.End.Point.Position : default);
        }

        public void Divide(BrushRoad road, INode<Vector2> point, Vector2 position)
        {
            var index = _strokes.FindIndex(stroke => stroke.Road == road);
            var (front, back) = _strokes[index].Divide(point, position);
            _strokes[index] = front;
            _strokes.Insert(index + 1, back);
        }

        public void Apply(BrushRoad road, Template template)
        {
            var index = _strokes.FindIndex(stroke => stroke.Road == road);
            _strokes[index] = _strokes[index].Apply(template);
        }

        // Points --------------------
        public (Stroke Stroke, SpineSide Side)[] FindEnds(INode<Vector2> point) => _strokes
            .Where(stroke => stroke.From.Point == point || stroke.To.Point == point)
            .Select(stroke => (stroke, stroke.From.Point == point ? SpineSide.Start : SpineSide.End)).ToArray();

        // For each end the number of the one that it branches off, or -1.
        public static int[] FindSources((Stroke Stroke, SpineSide Side)[] ends) => ends.Select(each =>
        {
            var own = each.Stroke.GetEnd(each.Side);
            return own.IsBranch
                ? Array.FindIndex(ends, end => end.Stroke.Line == own.Source && end.Side == own.SourceSide) : -1;
        }).ToArray();

        // The cuts are in the order of the ends. Null when the roads cannot meet like this.
        public BrushJoin FindJoin(INode<Vector2> point)
        {
            var ends = FindEnds(point);
            return BrushJoin.Find(GetArms(ends), FindSources(ends));
        }

        private static BrushArm[] GetArms((Stroke Stroke, SpineSide Side)[] ends) =>
            ends.Select(end => end.Stroke.GetArm(end.Side)).ToArray();

        // How much of a road is left out at one of its ends. Where others were taken away it can be less than its
        // corners need.
        public float FindCut(RoadLine line, SpineSide side)
        {
            var stroke = _strokes.Find(each => each.Line == line);
            var other = side == SpineSide.Start ? SpineSide.End : SpineSide.Start;
            var room = stroke.Way.Length() - FindCut(other) - MinLength;
            return Math.Max(0f, Math.Min(FindCut(side), room));

            float FindCut(SpineSide side)
            {
                var point = stroke.GetEnd(side).Point;
                var index = Array.FindIndex(FindEnds(point), end => end.Stroke.Line == line && end.Side == side);
                return FindJoin(point)?.Cuts[index] ?? 0f;
            }
        }

        // The points of all roads that lie somewhere else than now.
        public IEnumerable<INode<Vector2>> FindMoved() => _strokes
            .Where(stroke => stroke.FromPlace != stroke.From.Node.Position || stroke.ToPlace != stroke.To.Node.Position)
            .SelectMany(stroke => new[] { stroke.From.Point, stroke.To.Point }).Distinct();

        // Whether the roads at some points can go on into each other, and are long enough.
        public bool Fits(IReadOnlyCollection<INode<Vector2>> points) => FindFault(points) == null;

        public Fault? FindFault(IReadOnlyCollection<INode<Vector2>> points)
        {
            var strokes = _strokes.Where(stroke =>
                points.Contains(stroke.From.Point) || points.Contains(stroke.To.Point)).ToArray();
            var joins = strokes.SelectMany(stroke => new[] { stroke.From.Point, stroke.To.Point }).Distinct()
                .Select(point => (Point: point, Ends: FindEnds(point), Join: FindJoin(point))).ToArray();
            foreach (var (point, ends, _) in joins)
            {
                var fault = BrushJoin.FindFault(GetArms(ends), FindSources(ends));
                if (fault != BrushFault.None) return new Fault(fault, point);
            }

            // What each end gives, and how much it needs besides.
            var needs = joins.SelectMany(each => each.Ends.Zip(each.Join.Cuts, (end, cut) =>
                (end.Stroke, Cut: cut, each.Join.Remainder)));
            foreach (var road in needs.GroupBy(end => (end.Stroke.From.Point, end.Stroke.To.Point, end.Stroke.Way))
                .Where(road => road.Count() == 2))
            {
                var needed = road.Sum(end => end.Cut) + Math.Max(MinLength, road.Max(end => end.Remainder));
                if (!(road.Key.Way.Length() >= needed - LengthTolerance)) return new Fault(road.First().Stroke, needed);
            }

            return null;
        }
    }
}
