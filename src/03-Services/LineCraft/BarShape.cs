using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    // A solid between its first and its last ring. Every ring has the same points in the same order, so that the
    // triangles fill the last one as they are and the first one turned around. An open part has only its sides, without
    // the one from the last point back to the first.
    internal class BarPart
    {
        // Front
        public IReadOnlyList<Vector3[]> Rings { get; }
        // Where each ring lies along the line, or across the corner that a block fills.
        public IReadOnlyList<float> Distances { get; }
        // The way around a ring to each of its points, and back to the first one.
        public IReadOnlyList<float> Widths { get; }
        public IReadOnlyList<(int A, int B, int C)> Triangles { get; }
        public bool IsOpen => Triangles.Count == 0;


        // Content
        public BarPart(
            IReadOnlyList<(Vector3[] Points, float Distance)> rings, IReadOnlyList<(int A, int B, int C)> triangles)
        {
            Rings = rings.Select(ring => ring.Points).ToArray();
            Distances = rings.Select(ring => ring.Distance).ToArray();
            Triangles = triangles;

            // The first ring is never on a corner, where it would be wider.
            var first = Rings[0];
            var widths = new float[first.Length + 1];
            for (int i = 0; i < first.Length; i++)
                widths[i + 1] = widths[i] + Vector3.Distance(first[i], first[(i + 1) % first.Length]);
            Widths = widths;
        }

        // Whether only the positions are different.
        public bool HasLayoutOf(BarPart other) =>
            Rings.Count == other.Rings.Count
            && Rings[0].Length == other.Rings[0].Length
            && Triangles.SequenceEqual(other.Triangles);
    }

    // Works out where the mesh of one bar is.
    internal class BarShape
    {
        // Front
        public IReadOnlyList<BarPart> Parts => _parts;

        // Internal
        // How far a bar may be off its line without being seen, for each unit of its size.
        private const float HiddenShift = 0.1f;
        private readonly List<BarPart> _parts = new();
        private readonly Section _section;
        private List<(Vector3[] Points, float Distance)> _rings = new();


        // Content --------------------
        // Construction
        // Each of the places has a Point or is a bend of a curve. The bar goes on behind the first and the last one by
        // the given lengths. Up is for its first leg.
        public BarShape(
            IReadOnlyList<(Place Place, Point Point)> places,
            Section section,
            Func<Point, Corner> getCorner,
            Vector3 up,
            float start,
            float end)
        {
            _section = section;

            var stops = FindStops(places);
            var frame = Frame.Upright(GetAlong(0), up);
            var (low, isOpen) = (-start, true);

            for (int i = 0; i < stops.Count - 1; i++)
            {
                var (from, to) = (places[stops[i]].Place, places[stops[i + 1]].Place);
                var length = to.Distance - from.Distance;
                var marks = places.Skip(stops[i] + 1).Take(stops[i + 1] - stops[i] - 1)
                    .Select(each => each.Place.Distance - from.Distance);

                if (i == stops.Count - 2)
                {
                    AddLeg(frame, from, low, length + end, marks, isOpen, true);
                    ClosePart();
                    break;
                }

                // A curve goes on smoothly, whatever the corners look like.
                var corner = to.IsCorner ? getCorner(places[stops[i + 1]].Point) : Corner.Mitered;
                var bend = new Bend(frame, GetAlong(i + 1));
                var reach = GetReach(bend, corner);
                AddLeg(frame, from, low, length - reach, marks, isOpen, corner.IsBlock);

                if (corner.IsBlock)
                {
                    ClosePart();
                    AddBlock(bend, to.Position, reach, corner.Margin);
                }
                else
                {
                    var ring = section.Outline.Select(point => to.Position + bend.ToTip(point)).ToArray();
                    _rings.Add((ring, to.Distance));
                }

                (frame, low, isOpen) = (bend.After, reach, corner.IsBlock);
            }

            Vector3 GetAlong(int leg) =>
                Vector3.Normalize(places[stops[leg + 1]].Place.Position - places[stops[leg]].Place.Position);
        }

        // Stops
        // Both ends and the bends. A bend of a curve can lie so near to another one that their rings would cross, and
        // is left out when the bar goes on almost the same way without it.
        private List<int> FindStops(IReadOnlyList<(Place Place, Point Point)> places)
        {
            var stops = Enumerable.Range(0, places.Count)
                .Where(i => i == 0 || i == places.Count - 1 || places[i].Place.IsBend).ToList();
            var size = _section.Outline.Max(point => point.Length());

            for (int i = 1; i < stops.Count - 1; i++)
            {
                if (places[stops[i]].Point != null || !(IsCrowded(i - 1) || IsCrowded(i))) continue;
                if (GetShift(i) <= size * HiddenShift) stops.RemoveAt(i--);
            }

            return stops;

            Vector3 GetWay(int leg) => places[stops[leg + 1]].Place.Position - places[stops[leg]].Place.Position;

            bool IsCrowded(int leg) => GetWay(leg).Length() < GetReach(leg) + GetReach(leg + 1);

            // How far the ring at a stop leans along the legs.
            float GetReach(int stop)
            {
                if (stop == 0 || stop == stops.Count - 1) return 0f;
                var (before, after) = (Vector3.Normalize(GetWay(stop - 1)), Vector3.Normalize(GetWay(stop)));
                return size * (after - before).Length() / Math.Max((after + before).Length(), 0.001f);
            }

            // How far the stop lies beside the straight way between its neighbors.
            float GetShift(int stop)
            {
                var (before, after) = (GetWay(stop - 1), GetWay(stop));
                return Vector3.Cross(before, after).Length() / Math.Max((before + after).Length(), LinePath.MinGap);
            }
        }

        // Rings
        // Low and high are the ends of the straight bar, as distances from the start of the leg. An end that has no
        // ring of its own leans on the corner there.
        private void AddLeg(
            Frame frame, Place start, float low, float high, IEnumerable<float> marks, bool hasFirst, bool hasLast)
        {
            // Two blocks can leave no room for a bar between them.
            if (hasFirst && hasLast && high - low < LinePath.MinGap) return;

            if (hasFirst) AddRing(low);
            foreach (var mark in marks)
                if (mark > low + LinePath.MinGap && mark < high - LinePath.MinGap) AddRing(mark);
            if (hasLast) AddRing(high);

            void AddRing(float way)
            {
                var center = start.Position + frame.Along * way;
                var ring = _section.Outline.Select(point => center + frame.To(point)).ToArray();
                _rings.Add((ring, start.Distance + way));
            }
        }

        private void ClosePart()
        {
            if (_rings.Count > 0) _parts.Add(new BarPart(_rings, _section.Triangles));
            _rings = new List<(Vector3[] Points, float Distance)>();
        }

        // Corners
        // How far a corner takes the place of the straight bar.
        private float GetReach(Bend bend, Corner corner)
        {
            var (low, high) = bend.GetInwardRange(_section);
            if (!corner.IsBlock) return Math.Max(Math.Abs(low), Math.Abs(high)) * bend.Reach;

            return Math.Max((high + corner.Margin) * bend.Reach, (high - low) / 2f + corner.Margin);
        }

        // Seen along the axis of the turn, the block has the shape that both bars would have there.
        private void AddBlock(Bend bend, Vector3 center, float reach, float margin)
        {
            var (low, high) = bend.GetInwardRange(_section);
            var (bottom, top) = bend.Before.GetRange(_section, bend.Axis);
            (low, high) = (low - margin, high + margin);
            (bottom, top) = (bottom - margin, top + margin);
            var before = center - bend.Before.Along * reach;
            var after = center + bend.After.Along * reach;

            var outline = new[]
            {
                before + bend.InwardBefore * low,
                center + bend.Tip * low,
                after + bend.InwardAfter * low,
                after + bend.InwardAfter * high,
                center + bend.Tip * high,
                before + bend.InwardBefore * high,
            };
            var triangles = new[] { (0, 1, 4), (0, 4, 5), (1, 2, 3), (1, 3, 4) };

            // From a right angle on, both bars meet inside of the turn and these three corners are one.
            if (reach - high * bend.Reach < LinePath.MinGap)
            {
                outline = new[] { outline[0], outline[1], outline[2], outline[4] };
                triangles = new[] { (0, 1, 3), (1, 2, 3) };
            }

            _parts.Add(new BarPart(new[] { GetRing(bottom), GetRing(top) }, triangles));

            (Vector3[] Points, float Distance) GetRing(float height) =>
                (outline.Select(point => point + bend.Axis * height).ToArray(), height);
        }
    }
}
