using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    // A solid between its first and its last ring. Every ring has the same points in the same order, so that the
    // triangles fill the last one as they are and the first one turned around.
    internal class BarPart
    {
        // Front
        public IReadOnlyList<Vector3[]> Rings { get; }
        public IReadOnlyList<(int A, int B, int C)> Triangles { get; }


        // Content
        public BarPart(IReadOnlyList<Vector3[]> rings, IReadOnlyList<(int A, int B, int C)> triangles) =>
            (Rings, Triangles) = (rings, triangles);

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
        private readonly List<BarPart> _parts = new();
        private readonly Section _section;
        private List<Vector3[]> _rings = new();


        // Content --------------------
        // Construction
        // The bar goes on behind both ends of the points by the given lengths. Up is for its first leg.
        public BarShape(
            IReadOnlyList<Point> points,
            Section section,
            Func<Point, Corner> getCorner,
            Vector3 up,
            float start,
            float end)
        {
            _section = section;

            var stops = Enumerable.Range(0, points.Count)
                .Where(i => i == 0 || i == points.Count - 1 || points[i].IsCorner).ToArray();
            var frame = Frame.Upright(GetAlong(0), up);
            var (low, isOpen) = (-start, true);

            for (int i = 0; i < stops.Length - 1; i++)
            {
                var (from, to) = (points[stops[i]], points[stops[i + 1]]);
                var length = to.Distance - from.Distance;
                var marks = points.Skip(stops[i] + 1).Take(stops[i + 1] - stops[i] - 1)
                    .Select(point => point.Distance - from.Distance);

                if (i == stops.Length - 2)
                {
                    AddLeg(frame, from.Position, low, length + end, marks, isOpen, true);
                    ClosePart();
                    break;
                }

                var corner = getCorner(to);
                var bend = new Bend(frame, GetAlong(i + 1));
                var reach = GetReach(bend, corner);
                AddLeg(frame, from.Position, low, length - reach, marks, isOpen, corner.IsBlock);

                if (corner.IsBlock)
                {
                    ClosePart();
                    AddBlock(bend, to.Position, reach, corner.Margin);
                }
                else _rings.Add(section.Outline.Select(point => to.Position + bend.ToTip(point)).ToArray());

                (frame, low, isOpen) = (bend.After, reach, corner.IsBlock);
            }

            Vector3 GetAlong(int leg) =>
                Vector3.Normalize(points[stops[leg + 1]].Position - points[stops[leg]].Position);
        }

        // Rings
        // Low and high are the ends of the straight bar, as distances from the start of the leg. An end that has no
        // ring of its own leans on the corner there.
        private void AddLeg(
            Frame frame, Vector3 start, float low, float high, IEnumerable<float> marks, bool hasFirst, bool hasLast)
        {
            // Two blocks can leave no room for a bar between them.
            if (hasFirst && hasLast && high - low < LinePath.MinGap) return;

            if (hasFirst) AddRing(low);
            foreach (var mark in marks)
                if (mark > low + LinePath.MinGap && mark < high - LinePath.MinGap) AddRing(mark);
            if (hasLast) AddRing(high);

            void AddRing(float distance) => _rings.Add(
                _section.Outline.Select(point => start + frame.Along * distance + frame.To(point)).ToArray());
        }

        private void ClosePart()
        {
            if (_rings.Count > 0) _parts.Add(new BarPart(_rings, _section.Triangles));
            _rings = new List<Vector3[]>();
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

            Vector3[] GetRing(float height) => outline.Select(point => point + bend.Axis * height).ToArray();
        }

        // A corner between two legs. Inward points to the inside of the turn, at a right angle to a leg.
        private class Bend
        {
            // Front
            public Frame Before { get; }
            public Frame After { get; }
            public Vector3 Axis { get; }
            public Vector3 InwardBefore { get; }
            public Vector3 InwardAfter { get; }
            // Where the sides of both legs meet, for each unit inward.
            public Vector3 Tip { get; }
            // The way from the corner to there along a leg, for each unit inward.
            public float Reach { get; }

            // Internal
            // The tip of a sharper turn would reach without end.
            private const float LongestTip = 4f;


            // Content
            public Bend(Frame before, Vector3 along)
            {
                var axis = Vector3.Cross(before.Along, along);
                Axis = axis.LengthSquared() > 1e-8f ? Vector3.Normalize(axis) : before.Y;
                InwardBefore = Vector3.Cross(Axis, before.Along);
                InwardAfter = Vector3.Cross(Axis, along);

                var middle = (InwardBefore + InwardAfter) / 2f;
                var cosine = middle.Length();
                Tip = cosine > 1f / LongestTip
                    ? middle / (cosine * cosine)
                    : Vector3.Normalize(along - before.Along) * LongestTip;
                Reach = MathF.Sqrt(Math.Max(Tip.LengthSquared() - 1f, 0f));

                Before = before;
                After = new Frame(along,
                    Axis * Vector3.Dot(before.X, Axis) + InwardAfter * Vector3.Dot(before.X, InwardBefore));
            }

            public Vector3 ToTip(Vector2 point)
            {
                var offset = Before.To(point);
                return Axis * Vector3.Dot(offset, Axis) + Tip * Vector3.Dot(offset, InwardBefore);
            }

            public (float Min, float Max) GetInwardRange(Section section) => Before.GetRange(section, InwardBefore);
        }
    }

    // How a section lies in space on a straight piece of a bar.
    internal readonly struct Frame
    {
        // Front
        public Vector3 Along { get; }
        public Vector3 X { get; }
        public Vector3 Y { get; }


        // Content
        public Frame(Vector3 along, Vector3 outward)
        {
            Along = along;
            X = Vector3.Normalize(outward - along * Vector3.Dot(outward, along));
            Y = Vector3.Cross(along, X);
        }

        // With the top as near to up as possible. A bar that goes there itself faces the front.
        public static Frame Upright(Vector3 along, Vector3 up)
        {
            var outward = Vector3.Cross(up, along);
            return new Frame(along, outward.LengthSquared() > 1e-6f ? outward : -Vector3.UnitZ);
        }

        public Vector3 To(Vector2 point) => X * point.X + Y * point.Y;

        public (float Min, float Max) GetRange(Section section, Vector3 direction) =>
            section.GetRange(new Vector2(Vector3.Dot(X, direction), Vector3.Dot(Y, direction)));
    }
}
