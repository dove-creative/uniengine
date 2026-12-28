using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    /// <summary>
    /// The ground inside of an outline of segments, as they are when it is made. It neither follows nor owns them.
    /// Areas may lie on each other, and can then be seen as one: FindFreeEdges tells what is left of an outline, and
    /// Unite gives the ground without anything twice.
    /// </summary>
    public class Area
    {
        // Front --------------------
        public IReadOnlyList<IReadOnlySegment<Vector2, float>> Outline { get; }
        /// <summary>
        /// The smallest coordinates of the outline.
        /// </summary>
        public Vector2 Min { get; }
        /// <summary>
        /// The largest coordinates of the outline.
        /// </summary>
        public Vector2 Max { get; }

        // Internal --------------------
        // Counterclockwise, without a gap.
        internal IReadOnlyList<Edge> Edges { get; }
        // Where the edges start, on the grid that areas are united on.
        internal GridPoint[] Way => _way ??= Edges.Select(edge => new GridPoint(edge.From)).ToArray();
        private GridPoint[] _way;

        // Between two hinges of a segment, with their distances along it.
        internal readonly struct Edge
        {
            public readonly Vector2 From;
            public readonly Vector2 To;
            public readonly int Segment;
            public readonly float Start;
            public readonly float End;

            public Edge(Vector2 from, Vector2 to, int segment, float start, float end) =>
                (From, To, Segment, Start, End) = (from, to, segment, start, end);

            public Edge Turn() => new(To, From, Segment, End, Start);

            // Twice the area of the triangle with a place, which is positive when the place lies on the left.
            public double GetSide(Vector2 place) => ((double)To.X - From.X) * ((double)place.Y - From.Y)
                - ((double)To.Y - From.Y) * ((double)place.X - From.X);
        }

        // How far apart two segments may be where one goes on into the other.
        private const float MeetingTolerance = 0.001f;
        private const float DefaultGap = 0.02f;


        // Content --------------------
        // Construction
        /// <summary>
        /// The segments follow each other around the ground, in either direction, and each of them can go either way.
        /// The last one ends where the first one starts.
        /// </summary>
        public Area(params IReadOnlySegment<Vector2, float>[] outline)
        {
            if (outline == null || outline.Contains(null)) throw new ArgumentNullException(nameof(outline));
            if (outline.Length == 0) throw new ArgumentException("An area needs an outline.", nameof(outline));
            if (outline.Any(segment => segment.Hinges.Count < 2))
                throw new ArgumentException(
                    "A segment without a shape cannot be a part of an outline.", nameof(outline));

            Outline = Array.AsReadOnly((IReadOnlySegment<Vector2, float>[])outline.Clone());
            Edges = CreateEdges();
            (Min, Max) = (
                Edges.Select(edge => edge.From).Aggregate(Vector2.Min),
                Edges.Select(edge => edge.From).Aggregate(Vector2.Max));
        }

        private Edge[] CreateEdges()
        {
            var edges = new List<Edge>();
            var (start, end) = (GetEnd(0, true), GetEnd(0, false));
            // The second segment tells which way the first one goes.
            var isForward = Outline.Count == 1 || Meets(end, GetEnd(1, true)) || Meets(end, GetEnd(1, false));
            var (first, place) = isForward ? (start, start) : (end, end);

            for (int i = 0; i < Outline.Count; i++)
            {
                var hinges = Outline[i].Hinges;
                if (i > 0) isForward = Meets(place, GetEnd(i, true));
                if (!Meets(place, GetEnd(i, isForward)))
                    throw new ArgumentException("The segments of an outline have to go on into each other.");

                for (int step = 1; step < hinges.Count; step++)
                {
                    var (from, to) = isForward
                        ? (hinges[step - 1], hinges[step])
                        : (hinges[hinges.Count - step], hinges[hinges.Count - step - 1]);
                    edges.Add(new Edge(place, to.Position, i, from.Distance, to.Distance));
                    place = to.Position;
                }
            }

            if (!Meets(place, first)) throw new ArgumentException("An outline has to come back to its start.");
            var last = edges[edges.Count - 1];
            edges[edges.Count - 1] = new Edge(last.From, first, last.Segment, last.Start, last.End);

            return edges.Sum(edge => edge.GetSide(first)) >= 0d
                ? edges.ToArray() : edges.Select(edge => edge.Turn()).Reverse().ToArray();

            Vector2 GetEnd(int segment, bool isStart)
            {
                var hinges = Outline[segment].Hinges;
                return hinges[isStart ? 0 : hinges.Count - 1].Position;
            }

            static bool Meets(Vector2 one, Vector2 other) => Vector2.Distance(one, other) <= MeetingTolerance;
        }

        // Questions --------------------
        /// <summary>
        /// Whether the outline goes around a position. Where the outline crosses itself, it only counts what lies on
        /// the same side of it as most of the ground.
        /// </summary>
        public bool Contains(Vector2 position)
        {
            if (position != Vector2.Clamp(position, Min, Max)) return false;
            var count = 0;

            foreach (var edge in Edges)
            {
                if (edge.From.Y > position.Y == edge.To.Y > position.Y) continue;
                var side = edge.GetSide(position);
                if (edge.To.Y > edge.From.Y ? side > 0d : side < 0d) count += edge.To.Y > edge.From.Y ? 1 : -1;
            }

            return count > 0;
        }

        /// <summary>
        /// Finds the parts of the outline that are still an edge when the area is seen as one with some others. An edge
        /// is free when none of them covers the ground right beside it, a small gap to the outside. So it is not free
        /// where another area lies against it, but where both have the same edge.
        /// </summary>
        public IReadOnlyList<AreaEdge> FindFreeEdges(IEnumerable<Area> others, float gap = DefaultGap)
        {
            if (others == null) throw new ArgumentNullException(nameof(others));
            if (!(gap > 0f) || float.IsInfinity(gap)) throw new ArgumentOutOfRangeException(nameof(gap));
            var near = others.Where(other => other != this && IsNear(other, Min, Max, gap)).ToArray();
            var parts = Outline.Select(_ => new List<(float From, float To)>()).ToArray();

            foreach (var edge in Edges)
                foreach (var (from, to) in FindFree(edge, near, gap))
                {
                    var (start, end) = (
                        edge.Start + (edge.End - edge.Start) * from, edge.Start + (edge.End - edge.Start) * to);
                    parts[edge.Segment].Add(start < end ? (start, end) : (end, start));
                }

            return parts.SelectMany((part, i) => Join(part)
                .Where(each => each.To - each.From > Math.Min(gap, Outline[i].Length / 2f))
                .Select(each => new AreaEdge(Outline[i], each.From, each.To))).ToArray();
        }

        private static bool IsNear(Area area, Vector2 min, Vector2 max, float gap) =>
            area.Min.X <= max.X + gap && area.Min.Y <= max.Y + gap
            && area.Max.X >= min.X - gap && area.Max.Y >= min.Y - gap;

        // As rates of the way along the edge.
        private static IEnumerable<(float From, float To)> FindFree(Edge edge, Area[] areas, float gap)
        {
            var way = edge.To - edge.From;
            if (way == Vector2.Zero) yield break;
            // The ground lies on the left.
            var aside = Vector2.Normalize(new Vector2(way.Y, -way.X)) * gap;
            var beside = new Edge(edge.From + aside, edge.To + aside, 0, 0f, 1f);
            var (min, max) = (Vector2.Min(beside.From, beside.To), Vector2.Max(beside.From, beside.To));
            var near = areas.Where(area => IsNear(area, min, max, 0f)).ToArray();

            var last = 0f;
            foreach (var place in near.SelectMany(area => FindMeetings(beside, area)).OrderBy(rate => rate).Append(1f))
            {
                if (place <= last) continue;
                var middle = beside.From + way * ((last + place) / 2f);
                if (!near.Any(area => area.Contains(middle))) yield return (last, place);
                last = place;
            }
        }

        private static IEnumerable<float> FindMeetings(Edge edge, Area area)
        {
            foreach (var other in area.Edges)
            {
                var (from, to) = (edge.GetSide(other.From), edge.GetSide(other.To));
                if (from > 0d == to > 0d) continue;
                var (start, end) = (other.GetSide(edge.From), other.GetSide(edge.To));
                if (start > 0d != end > 0d) yield return (float)(start / (start - end));
            }
        }

        // Parts that go on into each other are one.
        private static IEnumerable<(float From, float To)> Join(List<(float From, float To)> parts)
        {
            (float From, float To)? last = null;

            foreach (var part in parts.OrderBy(part => part.From))
            {
                if (last is { } before && part.From - before.To <= MeetingTolerance)
                {
                    last = (before.From, Math.Max(before.To, part.To));
                    continue;
                }

                if (last is { } done) yield return done;
                last = part;
            }

            if (last is { } rest) yield return rest;
        }

        // Union --------------------
        /// <summary>
        /// The ground of some areas as one mesh, which has nothing twice where they lie on each other.
        /// </summary>
        public static AreaMesh Unite(params Area[] areas)
        {
            if (areas == null || areas.Contains(null)) throw new ArgumentNullException(nameof(areas));
            if (areas.Length == 0) return new AreaMesh(areas, Vector2.Zero, Vector2.One);

            return new AreaMesh(
                areas,
                areas.Select(area => area.Min).Aggregate(Vector2.Min) - Vector2.One,
                areas.Select(area => area.Max).Aggregate(Vector2.Max) + Vector2.One);
        }

        /// <summary>
        /// The part of it inside of a rectangle. Where the next rectangle begins, the mesh there has the same
        /// positions, so that both go on into each other without a gap.
        /// </summary>
        public static AreaMesh Unite(IEnumerable<Area> areas, Vector2 min, Vector2 max)
        {
            if (areas == null) throw new ArgumentNullException(nameof(areas));
            if (!(min.X < max.X && min.Y < max.Y)) throw new ArgumentException("The rectangle has no size.");
            return new AreaMesh(areas, min, max);
        }
    }
}
