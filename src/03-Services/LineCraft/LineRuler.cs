using System;
using System.Linq;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    // Measures where something lies beside a path: how far to its right, and at which distance along it. At a bend both
    // legs end where their sides meet.
    internal class LineRuler
    {
        // Front
        public float Length { get; }

        // Internal
        private readonly Place[] _stops;
        private readonly Frame[] _frames;
        // The way from each stop to a place that lies by one to the right of both of its legs.
        private readonly Vector3[] _tips;


        // Content
        public LineRuler(LinePath path)
        {
            (_stops, _frames, Length) = (path.Stops.ToArray(), path.GetFrames(), path.Length);
            _tips = Enumerable.Range(0, _stops.Length).Select(GetTip).ToArray();

            Vector3 GetTip(int stop) =>
                stop == 0 ? _frames[0].X
                : stop == _frames.Length ? _frames[stop - 1].X
                : new Bend(_frames[stop - 1], _frames[stop].Along).ToTip(Vector2.UnitX);
        }

        public (float Side, float Distance) Measure(Vector3 position)
        {
            var nearest = float.PositiveInfinity;
            var result = (0f, 0f);

            for (int leg = 0; leg < _frames.Length; leg++)
            {
                var frame = _frames[leg];
                var length = _stops[leg + 1].Distance - _stops[leg].Distance;
                var offset = position - _stops[leg].Position;
                var (side, along) = (Vector3.Dot(offset, frame.X), Vector3.Dot(offset, frame.Along));

                // On the inside of a turn the leg is shorter there, and on the outside it is longer.
                var start = leg == 0 ? float.NegativeInfinity : Vector3.Dot(_tips[leg], frame.Along) * side;
                var end = leg == _frames.Length - 1
                    ? float.PositiveInfinity
                    : length + Vector3.Dot(_tips[leg + 1], frame.Along) * side;

                // What lies away from the part of the plane that belongs to the leg belongs to another one.
                var outside = Math.Max(Math.Max(start - along, along - end), 0f);
                var height = Vector3.Dot(offset, frame.Y);
                var gap = outside > LinePath.MinGap
                    ? MathF.Max(outside, MathF.Abs(side)) * 1000f
                    : MathF.Sqrt(side * side + height * height);
                if (gap >= nearest) continue;

                var distance = along >= end - LinePath.MinGap ? length
                    : along <= start + LinePath.MinGap ? 0f
                    : Math.Clamp(along, 0f, length);
                (nearest, result) = (gap, (side, _stops[leg].Distance + distance));
            }

            return result;
        }
    }
}
