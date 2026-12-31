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
        internal const float LengthTolerance = 0.0001f;
        // Between the points and handles of two roads that are the same.
        private const float PlaceTolerance = 0.01f;
        // Of the turn that the inner edge of a curved road takes.
        private const float MinRadius = 1f;
        // As a part of it. Both parts of a road that is split are off by a little.
        private const float RadiusTolerance = 0.01f;

        // Internal
        private readonly List<Stroke> _strokes = new();

        // Why the roads at some points cannot be like this. Those at the Point do not go on into each other, or the
        // Road is shorter than its corners need, or turns with a smaller radius than its lanes need.
        public readonly struct Fault
        {
            public readonly BrushFault Kind;
            public readonly INode<Vector2> Point;
            public readonly Stroke? Road;
            public readonly float Found;
            public readonly float Needed;

            public Fault(BrushFault kind, INode<Vector2> point) =>
                (Kind, Point, Road, Found, Needed) = (kind, point, null, 0f, 0f);
            public Fault(BrushFault kind, Stroke road, float found, float needed) =>
                (Kind, Point, Road, Found, Needed) = (kind, null, road, found, needed);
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
            public readonly RoadShape Shape;
            // Where it begins on that line, and how long all of that is. Only a part of a line begins later.
            public readonly float Offset;
            public readonly float Whole;

            // Internal
            // From the points to both places.
            private readonly Vector2 _fromOffset;
            private readonly Vector2 _toOffset;
            private readonly Template _template;


            // Content
            public Stroke(BrushRoad road, RoadLine line, Template template, RoadShape shape,
                (BrushEnd End, Vector2 Offset) from, (BrushEnd End, Vector2 Offset) to,
                (float Offset, float Whole)? part = null)
            {
                (Road, Line, _template, Shape) = (road, line, template, shape);
                (Offset, Whole) = part ?? (0f, shape.Length);
                (From, _fromOffset) = from;
                (To, _toOffset) = to;
            }

            // Both parts have the same lanes as the whole road.
            public (Stroke Front, Stroke Back) Divide(INode<Vector2> point, float along)
            {
                var middle = (new BrushEnd(point), default(Vector2));
                var (front, back) = Shape.Divide(along);
                return (new Stroke(Road, Line, _template, front, (From, _fromOffset), middle, (Offset, Whole)),
                    new Stroke(Road, Line, _template, back, middle, (To, _toOffset), (Offset + along, Whole)));
            }

            // Whether another one lies all the way in the same place, from whichever end.
            public bool IsSameWay(Stroke other)
            {
                var (own, others) = (GetPlaces(Shape), GetPlaces(other.Shape));
                return Shape != other.Shape && own.Length == others.Length
                    && (IsNear(own, others) || IsNear(own, others.Reverse()));

                static Vector2[] GetPlaces(RoadShape shape) => shape.Handles.Prepend(shape.From).Append(shape.To).ToArray();
                static bool IsNear(IEnumerable<Vector2> one, IEnumerable<Vector2> other) =>
                    one.Zip(other, Vector2.Distance).All(gap => gap <= PlaceTolerance);
            }

            // As if it had been drawn like that.
            public Stroke Apply(Template template) =>
                new(null, Line, template, Shape, (From, _fromOffset), (To, _toOffset), (Offset, Whole));

            public BrushEnd GetEnd(SpineSide side) => side == SpineSide.Start ? From : To;

            // Without a look at the road that it starts beside.
            public BrushArm GetPlainArm(SpineSide side) => CreateArm(side);

            public BrushArm GetArm(SpineSide side)
            {
                var end = GetEnd(side);
                var offset = side == SpineSide.Start ? _fromOffset : _toOffset;
                var shift = end.SourceSide == SpineSide.Start ? end.Side : -end.Side;
                return CreateArm(side, offset, shift);
            }

            private BrushArm CreateArm(SpineSide side, Vector2 offset = default, float shift = 0f) => Road != null
                ? new BrushArm(Road.Avenue.GetEnd(side), Shape, offset, shift)
                : new BrushArm(_template, side, Shape, offset, shift);

            // On the inside of a turn, the edge of the pavement goes around in a smaller one.
            public Fault? FindTurn()
            {
                if (Shape.IsStraight) return null;

                var (start, end) = (CreateArm(SpineSide.Start), CreateArm(SpineSide.End));
                var (radii, own) = (Shape.FindRadii(), this);
                // Seen from the end, the left edge lies on the right.
                return Find(radii.Left, -Math.Min(start.Left, -end.Right))
                    ?? Find(radii.Right, Math.Max(start.Right, -end.Left));

                Fault? Find(float radius, float reach)
                {
                    var needed = Math.Max(reach, 0f) + MinRadius;
                    return radius >= needed * (1f - RadiusTolerance)
                        ? (Fault?)null : new Fault(BrushFault.Tight, own, radius, needed);
                }
            }
        }


        // Content --------------------
        // As if some points and handles lay somewhere else, or one road were another curve. The points beside a road
        // move along.
        public BrushPlan(
            IReadOnlyCollection<BrushRoad> roads,
            IReadOnlyDictionary<object, Vector2> places = null,
            (BrushRoad Road, RoadShape Shape)? bent = null)
        {
            var lines = roads.Select(road => road.Line).ToHashSet();
            _strokes.AddRange(roads.Select(road => new Stroke(
                road, road.Line, null, Move(road.Line, road.Shape, road.From.Node, road.To.Node),
                Read(road.From, lines, GetPlace), Read(road.To, lines, GetPlace))));

            Vector2 GetPlace(INode<Vector2> node) => places != null && places.TryGetValue(node, out var place) ? place
                : node is LanePoint { Line: { From: not null, To: not null } line } beside
                    ? beside.GetPosition(Move(line, line.Shape, line.From, line.To)) : node.Position;

            RoadShape Move(RoadLine line, RoadShape shape, INode<Vector2> from, INode<Vector2> to)
            {
                if (line == bent?.Road.Line) shape = bent.Value.Shape;
                // Only a handle that is there can be somewhere else.
                var handles = line.ShaperEntry?.Handles;
                return places == null || handles?.Any(places.ContainsKey) != true
                    ? shape.Move(GetPlace(from), GetPlace(to))
                    : shape.Move(GetPlace(from), GetPlace(to), handles
                        .Select(handle => places.TryGetValue(handle, out var place) ? place : handle.Position)
                        .ToArray());
            }
        }

        // Of what the lines are now, whether there are roads on them already or not.
        public BrushPlan(IReadOnlyCollection<RoadLine> lines)
        {
            _strokes.AddRange(lines.Select(line => new Stroke(line.Road, line, line.Template, line.Shape,
                Read(new BrushEnd(line.From), lines, GetPlace), Read(new BrushEnd(line.To), lines, GetPlace))));

            static Vector2 GetPlace(INode<Vector2> node) => node.Position;
        }

        private static (BrushEnd, Vector2) Read(
            BrushEnd end, IReadOnlyCollection<RoadLine> lines, Func<INode<Vector2>, Vector2> getPlace)
        {
            if (end.Source != null && !lines.Contains(end.Source)) end = end.GoAlone();
            return (end, end.IsBranch ? getPlace(end.Node) - getPlace(end.Point) : default);
        }

        // Changes
        public void Add(BrushEnd from, BrushEnd to, RoadShape shape, Template template)
        {
            _strokes.Add(new Stroke(null, null, template, shape, Read(from, shape.From), Read(to, shape.To)));

            static (BrushEnd, Vector2) Read(BrushEnd end, Vector2 place) =>
                (end, end.IsBranch ? place - end.Point.Position : default);
        }

        public void Divide(BrushRoad road, INode<Vector2> point, Vector2 position)
        {
            var index = _strokes.FindIndex(stroke => stroke.Road == road);
            var (front, back) = _strokes[index].Divide(point, road.Measure(position));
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
            return FindHost(ends) is { } host ? FindJoin(ends, host) : BrushJoin.Find(GetArms(ends), FindSources(ends));
        }

        // The road whose lanes the others come to between both of its ends, and where. Null at any other point.
        public (Stroke Stroke, float Along)? FindHost((Stroke Stroke, SpineSide Side)[] ends)
        {
            foreach (var (stroke, side) in ends)
            {
                if (stroke.GetEnd(side) is not { IsBeside: true } end) continue;
                foreach (var host in _strokes.Where(host => host.Line == end.Source))
                {
                    var along = end.GetAlong(host.Whole) - host.Offset;
                    if (along >= 0f && along <= host.Shape.Length) return (host, along);
                }
            }

            return null;
        }

        private BrushJoin FindJoin((Stroke Stroke, SpineSide Side)[] ends, (Stroke Stroke, float Along) host)
        {
            var (stroke, along) = host;
            var others = new BrushBeside(stroke.GetPlainArm(SpineSide.Start), along,
                ends.Select(end => (end.Stroke.GetPlainArm(end.Side), end.Stroke.GetEnd(end.Side).Side)).ToArray(),
                (FindRest(SpineSide.Start), stroke.Shape.Length - FindRest(SpineSide.End)));
            return new BrushJoin(others);

            // What the ends of the road leave out, and what has to be left between two Junctions.
            float FindRest(SpineSide side)
            {
                var point = stroke.GetEnd(side).Point;
                var beside = FindEnds(point);
                var index = Array.FindIndex(beside, end => end.Stroke.Shape == stroke.Shape && end.Side == side);
                return (point == null || index < 0 ? 0f : FindJoin(point).Cuts[index]) + MinLength;
            }
        }

        // The points at which others come to the lanes of a road between both of its ends.
        public INode<Vector2>[] FindBeside(RoadLine line) => _strokes.SelectMany(stroke => new[] { stroke.From, stroke.To })
            .Where(end => end.IsBeside && end.Source == line).Select(end => end.Point).Distinct().ToArray();

        private static BrushArm[] GetArms((Stroke Stroke, SpineSide Side)[] ends) =>
            ends.Select(end => end.Stroke.GetArm(end.Side)).ToArray();

        // How much of a road is left out at one of its ends. Where others were taken away it can be less than its
        // corners need.
        public float FindCut(RoadLine line, SpineSide side)
        {
            var stroke = _strokes.Find(each => each.Line == line);
            var other = side == SpineSide.Start ? SpineSide.End : SpineSide.Start;
            var room = stroke.Shape.Length - FindCut(other) - MinLength;
            return Math.Max(0f, Math.Min(FindCut(side), room));

            float FindCut(SpineSide side)
            {
                var point = stroke.GetEnd(side).Point;
                var index = Array.FindIndex(FindEnds(point), end => end.Stroke.Line == line && end.Side == side);
                return FindJoin(point)?.Cuts[index] ?? 0f;
            }
        }

        // The points of all roads that lie somewhere else than now, or are other curves.
        public IEnumerable<INode<Vector2>> FindMoved() => _strokes
            .Where(stroke => stroke.Shape.From != stroke.From.Node.Position
                || stroke.Shape.To != stroke.To.Node.Position
                || stroke.Road?.Shape.HasSameBend(stroke.Shape) == false)
            .SelectMany(stroke => new[] { stroke.From.Point, stroke.To.Point }).Distinct();

        // Whether the roads at some points can go on into each other, and are long enough.
        public bool Fits(IReadOnlyCollection<INode<Vector2>> points) => FindFault(points) == null;

        public Fault? FindFault(IReadOnlyCollection<INode<Vector2>> points)
        {
            // A road that others come to has to have room for all of them.
            var strokes = _strokes.Where(stroke =>
                points.Contains(stroke.From.Point) || points.Contains(stroke.To.Point)).ToArray();
            var hosts = points.Where(point => point != null).Select(point => FindHost(FindEnds(point)))
                .Where(host => host != null).Select(host => host.Value.Stroke)
                .Concat(strokes.Where(stroke => stroke.Line != null)).ToArray();
            strokes = strokes.Union(hosts).Union(hosts.SelectMany(host => FindBeside(host.Line))
                .SelectMany(FindEnds).Select(end => end.Stroke)).ToArray();
            var joins = strokes.SelectMany(stroke => new[] { stroke.From.Point, stroke.To.Point }).Distinct()
                .Select(point => (Point: point, Ends: FindEnds(point), Join: FindJoin(point))).ToArray();
            foreach (var (point, ends, join) in joins)
            {
                var fault = join.Beside?.Fault ?? BrushJoin.FindFault(GetArms(ends), FindSources(ends));
                if (fault == BrushFault.None && ends.Any(IsLost)) fault = BrushFault.NoRoom;
                if (fault != BrushFault.None) return new Fault(fault, point);
            }

            foreach (var stroke in strokes)
                if (_strokes.Any(other => stroke.IsSameWay(other)))
                    return new Fault(BrushFault.Double, stroke, stroke.Shape.Length, 0f);

            // Two of them on one side of a road.
            foreach (var parts in joins.Where(each => each.Join.Beside is { Lanes: { Count: > 0 } })
                .GroupBy(each => FindHost(each.Ends).Value.Stroke.Shape))
            {
                var order = parts.OrderBy(each => each.Join.Beside.From).ToArray();
                for (int i = 0; i < order.Length; i++)
                    for (int j = i + 1; j < order.Length; j++)
                        if (order[j].Join.Beside.IsCrowded(order[i].Join.Beside))
                            return new Fault(BrushFault.NoRoom, order[j].Point);
            }

            foreach (var stroke in strokes)
                if (stroke.FindTurn() is { } turn) return turn;

            // What each end gives, and how much it needs besides.
            var needs = joins.SelectMany(each => each.Ends.Zip(each.Join.Cuts, (end, cut) =>
                (end.Stroke, Cut: cut, each.Join.Remainder)));
            foreach (var road in needs.GroupBy(end => end.Stroke.Shape).Where(road => road.Count() == 2))
            {
                var needed = road.Sum(end => end.Cut) + Math.Max(MinLength, road.Max(end => end.Remainder));
                if (!(road.Key.Length >= needed - LengthTolerance))
                    return new Fault(BrushFault.Short, road.First().Stroke, road.Key.Length, needed);
            }

            return null;

            // The other road does not reach the place any more where one came to it, or is divided right there.
            bool IsLost((Stroke Stroke, SpineSide Side) end) => end.Stroke.GetEnd(end.Side) is { IsBeside: true } beside
                && _strokes.Where(host => host.Line == beside.Source).Any(host =>
                    beside.GetAlong(host.Whole) is var along && (!(along >= 0f && along <= host.Whole)
                        || host.Offset > 0f && MathF.Abs(along - host.Offset) <= BrushEnd.EndTolerance));
        }
    }
}
