using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A line of a structure. Bars run along it, and its marks say where the bars along the other axes stand.
    /// </summary>
    public class Axis : IEventSubject<AxisEvents>
    {
        // Front --------------------
        // Line
        /// <summary>
        /// A straight segment, or a route through straight segments. The axis follows it and does not own it.
        /// </summary>
        public IReadOnlySegment<Vector3, Quaternion> Path { get; }
        /// <summary>
        /// Both ends, the marks, and the corners, in the order of the path. Empty as long as the path has no length
        /// or is not made of connected straight segments.
        /// </summary>
        public IReadOnlyList<AxisPoint> Points { get; private set; } = Array.Empty<AxisPoint>();
        public float Length => Points.Count == 0 ? 0f : Points[Points.Count - 1].Distance;
        public Marks Marks
        {
            get => _marks;
            set
            {
                ThrowIfDisposed();
                _marks = value ?? throw new ArgumentNullException(nameof(value));
                Refresh();
            }
        }

        // Bars
        /// <summary>
        /// The section of the bars along this axis. Without one the axis only places the bars along the others.
        /// </summary>
        public Section Section
        {
            get => _section;
            set => SetStyle(ref _section, value);
        }
        public Corner Corner
        {
            get => _corner;
            set => SetStyle(ref _corner, value ?? throw new ArgumentNullException(nameof(value)));
        }
        /// <summary>
        /// The material number of the bars along this axis.
        /// </summary>
        public int Material
        {
            get => _material;
            set => SetStyle(ref _material, value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)));
        }

        // Property
        public bool IsDisposed => _eventHub.IsDisposed;
        public IEventHub<AxisEvents> EventHub => _eventHub;

        // Internal
        internal const float MinGap = 0.0001f;
        private const float StraightSine = 0.001f;
        private readonly EventHub<AxisEvents> _eventHub;
        private Marks _marks = Marks.None;
        private Section _section;
        private Corner _corner = Corner.Mitered;
        private int _material;


        // Content --------------------
        // Construction
        public Axis(IReadOnlySegment<Vector3, Quaternion> path)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            if (path.IsDisposed) throw new ArgumentException("The path is disposed.", nameof(path));

            _eventHub = new EventHub<AxisEvents>(this);
            path.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & (int)(GeoEvents.AnyConnection | GeoEvents.Shape)) != 0, Refresh)
                .OnDisposing(Dispose);
            Points = Measure();
        }

        private void SetStyle<T>(ref T field, T value)
        {
            ThrowIfDisposed();
            if (EqualityComparer<T>.Default.Equals(field, value)) return;

            field = value;
            _eventHub.Update(AxisEvents.Style);
        }

        // Points
        // A route reports once for each of its segments that follow a Node, and the first time is enough.
        internal void Refresh()
        {
            var points = Measure();
            if (points.SequenceEqual(Points)) return;

            Points = points;
            _eventHub.Update(AxisEvents.Shape);
        }

        private AxisPoint[] Measure()
        {
            var line = new List<Vector3>();
            if (!TryAddLine(Path, true, line)) return Array.Empty<AxisPoint>();
            RemoveStraightPoints(line);
            if (line.Count < 2) return Array.Empty<AxisPoint>();

            var distances = new float[line.Count];
            for (int i = 1; i < line.Count; i++)
                distances[i] = distances[i - 1] + Vector3.Distance(line[i - 1], line[i]);

            var length = distances[line.Count - 1];
            var points = line.Select((position, i) => new AxisPoint(
                position, distances[i], i == 0 || i == line.Count - 1, i > 0 && i < line.Count - 1)).ToList();

            foreach (var mark in _marks.GetDistances(length).Where(mark => mark > 0f && mark < length).OrderBy(x => x))
            {
                var index = points.FindIndex(point => point.Distance > mark - MinGap);
                var next = points[index];

                // Too near for a cell of its own, but a corner can be a mark as well.
                if (next.Distance <= mark + MinGap)
                {
                    points[index] = new AxisPoint(next.Position, next.Distance, true, next.IsCorner);
                    continue;
                }

                var leg = Array.FindIndex(distances, distance => distance > mark);
                var rate = (mark - distances[leg - 1]) / (distances[leg] - distances[leg - 1]);
                points.Insert(index, new AxisPoint(
                    Vector3.Lerp(line[leg - 1], line[leg], rate), mark, true, false));
            }

            return points.ToArray();
        }

        // Nodes are asked directly, because a Node that moves tells its segments one after another.
        private bool TryAddLine(IReadOnlySegment segment, bool isForward, List<Vector3> line)
        {
            if (segment is IRoute route)
            {
                var views = isForward ? route.Views : route.Views.Reverse();
                return route.Views.Count > 0
                    && views.All(view => TryAddLine(view.Source, view.IsForward == isForward, line));
            }

            if (segment is not ILinearSegment<Vector3, Quaternion>
                || segment.From is not IPositioned<Vector3> from
                || segment.To is not IPositioned<Vector3> to)
                return false;

            var (start, end) = isForward ? (from.Position, to.Position) : (to.Position, from.Position);
            if (line.Count == 0) line.Add(start);
            if (Vector3.Distance(line[line.Count - 1], start) > MinGap) return false;
            if (Vector3.Distance(line[line.Count - 1], end) > MinGap) line.Add(end);

            return true;
        }

        private void RemoveStraightPoints(List<Vector3> line)
        {
            for (int i = line.Count - 2; i > 0; i--)
            {
                var before = Vector3.Normalize(line[i] - line[i - 1]);
                var after = Vector3.Normalize(line[i + 1] - line[i]);
                if (Vector3.Cross(before, after).Length() < StraightSine && Vector3.Dot(before, after) > 0f)
                    line.RemoveAt(i);
            }
        }

        // Lifetime
        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Axis));
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            Path.EventHub.Disconnect(this);
            _eventHub.Dispose();
        }
    }
}
