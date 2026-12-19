using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    // Works out where the mesh between two lines is. Both sides get a point wherever one of them has a bend, at the
    // same distance along the third line, so that the triangles never fold over each other.
    internal class SurfaceShape
    {
        // Front
        public static SurfaceShape Empty { get; } = new();
        public IReadOnlyList<(Vector3 Position, Vector2 UV)> Points { get; }
            = Array.Empty<(Vector3 Position, Vector2 UV)>();
        public IReadOnlyList<(int A, int B, int C)> Triangles { get; } = Array.Empty<(int A, int B, int C)>();

        // A place on one of the sides.
        private readonly struct Mark
        {
            public Vector3 Position { get; }
            public float Side { get; }
            public float Distance { get; }


            public Mark(Vector3 position, float side, float distance) =>
                (Position, Side, Distance) = (position, side, distance);

            public static Mark Between(Mark from, Mark to, float distance)
            {
                var rate = (distance - from.Distance) / (to.Distance - from.Distance);
                var side = from.Side + (to.Side - from.Side) * rate;
                return new Mark(Vector3.Lerp(from.Position, to.Position, rate), side, distance);
            }
        }


        // Content --------------------
        // Construction
        private SurfaceShape() { }
        public SurfaceShape(Line left, Line right, Line along, float height)
        {
            var ruler = new LineRuler(along.Path);
            var gap = Math.Max(LinePath.MinGap, ruler.Length * 0.00001f);
            var (leftMarks, rightMarks) = (GetMarks(left.Path, ruler), GetMarks(right.Path, ruler));
            var lefts = Complete(leftMarks, rightMarks, gap);
            var rights = Complete(rightMarks, leftMarks, gap);

            var points = new List<(Vector3 Position, Vector2 UV)>();
            var triangles = new List<(int A, int B, int C)>();
            var lift = left.Up * height;
            var (i, j) = (0, 0);
            var a = Add(lefts[0], null);
            var b = Add(rights[0], a);

            while (i < lefts.Count - 1 || j < rights.Count - 1)
            {
                var goesLeft = j == rights.Count - 1 || (i < lefts.Count - 1 && IsLeftNext());
                var next = goesLeft ? Add(lefts[++i], b) : Add(rights[++j], a);
                if (next != a && next != b && a != b) triangles.Add((b, a, next));

                if (goesLeft) a = next;
                else b = next;
            }

            // Where both sides go together there is nothing to fill.
            var used = triangles.SelectMany(each => new[] { each.A, each.B, each.C }).Distinct().ToArray();
            var numbers = new int[points.Count];
            for (int k = 0; k < used.Length; k++) numbers[used[k]] = k;
            Points = used.Select(number => points[number]).ToArray();
            Triangles = triangles.Select(each => (numbers[each.A], numbers[each.B], numbers[each.C])).ToArray();

            // The side that comes to its next point first, or the one that lies behind when they do so together. A side
            // can have several points beside the same place, which need the other one to be there.
            bool IsLeftNext()
            {
                var (onLeft, onRight) = (lefts[i + 1].Distance, rights[j + 1].Distance);
                return Math.Abs(onLeft - onRight) > gap
                    ? onLeft < onRight
                    : lefts[i].Distance <= rights[j].Distance;
            }

            // Where both sides meet they have one point.
            int Add(Mark mark, int? beside)
            {
                var position = mark.Position + lift;
                if (beside is { } other && Vector3.Distance(points[other].Position, position) <= LinePath.MinGap)
                    return other;

                points.Add((position, new Vector2(mark.Side, mark.Distance)));
                return points.Count - 1;
            }
        }

        // Sides
        // They go on along the third line, or stay beside the same place of it.
        private List<Mark> GetMarks(LinePath path, LineRuler ruler)
        {
            var marks = new List<Mark>();

            foreach (var stop in path.Stops)
            {
                var (side, distance) = ruler.Measure(stop.Position);
                if (marks.Count > 0) distance = Math.Max(distance, marks[marks.Count - 1].Distance);
                marks.Add(new Mark(stop.Position, side, distance));
            }

            return marks;
        }

        // Adds the places where only the other side has a bend.
        private List<Mark> Complete(List<Mark> marks, List<Mark> others, float gap)
        {
            var completed = new List<Mark> { marks[0] };
            var other = 0;

            for (int i = 1; i < marks.Count; i++)
            {
                var (from, to) = (marks[i - 1], marks[i]);

                for (; other < others.Count && others[other].Distance < to.Distance - gap; other++)
                    if (others[other].Distance > completed[completed.Count - 1].Distance + gap)
                        completed.Add(Mark.Between(from, to, others[other].Distance));

                completed.Add(to);
            }

            return completed;
        }
    }
}
