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
    /// A segment with points on it. It only knows where things are, and the Rule of a Blueprint decides what they
    /// become.
    /// </summary>
    public class Line : IEventSubject<LineEvents>
    {
        // Front --------------------
        // Place
        /// <summary>
        /// The segment or route that the line follows and does not own. A planar one lies on the ground: its X and Y
        /// are the X and Z of the line.
        /// </summary>
        public IReadOnlySegment Segment { get; }
        public float Length => Path.Length;
        /// <summary>
        /// Where the top of the line is. It is the Up of its first segment in space, and otherwise +Y.
        /// </summary>
        public Vector3 Up => Path.Up;

        // Points
        /// <summary>
        /// The line whose points have a FollowPoint here.
        /// </summary>
        public Line Parent { get; }
        /// <summary>
        /// Both ends, the corners, and the points that were added or follow the parent, in the order of the line.
        /// Empty as long as the segment has no length or is not connected.
        /// </summary>
        public IReadOnlyList<Point> Points { get; private set; } = Array.Empty<Point>();

        // Property
        public bool IsDisposed { get; private set; }
        public IEventHub<LineEvents> EventHub => _eventHub;

        // Internal
        internal LinePath Path { get; private set; } = LinePath.Empty;
        // Whether everything that follows the line knows its points.
        internal bool IsSettled { get; private set; } = true;
        // How far behind the start of the parent the line starts.
        internal float Offset { get; private protected set; }
        // While this is true, the line stays as it is. Whoever changes its segment in several steps refreshes it then.
        internal Func<bool> IsWaiting { get; set; } = () => false;
        private const float LengthTolerance = 0.00001f;
        private readonly EventHub<LineEvents> _eventHub;
        private readonly Line[] _sources;
        private readonly Dictionary<Point, FollowPoint> _followPoints = new();
        private readonly List<Point> _addedPoints = new();
        private readonly ActualPoint[] _ends;
        private readonly List<(object Node, ActualPoint Point)> _corners = new();
        private bool _isDetached;
        private bool _isRefreshing;
        private bool _hasToRefresh;


        // Content --------------------
        // Construction
        /// <summary>
        /// Makes a line along a segment. With a parent it has to be as long as the parent, and follows its points.
        /// </summary>
        public Line(IReadOnlySegment<Vector3, Quaternion> segment, Line parent = null)
            : this((IReadOnlySegment)segment, parent) { }

        /// <summary>
        /// Makes a line along a planar segment. What lies to the right of the segment lies to the right of the line,
        /// seen from above.
        /// </summary>
        public Line(IReadOnlySegment<Vector2, float> segment, Line parent = null)
            : this((IReadOnlySegment)segment, parent) { }

        private Line(IReadOnlySegment segment, Line parent)
            : this(segment, parent, parent == null ? Array.Empty<Line>() : new[] { parent })
        {
            if (!HasLengthOfParent(new LinePath(segment)))
            {
                Dispose();
                throw new ArgumentException("The line has to be as long as its parent.", nameof(parent));
            }

            segment.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & (int)(GeoEvents.AnyConnection | GeoEvents.Shape)) != 0, Refresh)
                .OnDisposing(Dispose);
            Refresh();
        }

        // The sources are the lines that this one has to follow.
        private protected Line(IReadOnlySegment segment, Line parent, Line[] sources)
        {
            if (segment == null) throw new ArgumentNullException(nameof(segment));
            if (segment.IsDisposed) throw new ArgumentException("The segment is disposed.", nameof(segment));
            if (sources.Any(source => source.IsDisposed)) throw new ArgumentException("The parent is disposed.");

            (Segment, Parent, _sources) = (segment, parent, sources);
            _ends = new[]
            {
                new ActualPoint(this, new Location(0f), PointOrigin.End),
                new ActualPoint(this, new Location(0f, isForward: false), PointOrigin.End),
            };

            _eventHub = new EventHub<LineEvents>(this);
            foreach (var source in sources)
                source.EventHub.Connect(this).OnUpdatedWhen(LineEvents.Points, Refresh).OnDisposing(Dispose);
        }

        // Points
        /// <summary>
        /// Adds a point. What lies outside of a short line comes back when the line is long enough.
        /// </summary>
        public ActualPoint AddPoint(Location location)
        {
            ThrowIfDisposed();
            var point = new ActualPoint(this, location, PointOrigin.Added);
            _addedPoints.Add(point);
            Refresh();

            return point;
        }

        /// <summary>
        /// Adds a point that goes where a pin goes. It has a place as long as the pin is on the segment of the line, or
        /// on one of those that its route goes along, and ends together with the pin.
        /// </summary>
        public PinnedPoint AddPoint(ISegmentPin pin)
        {
            ThrowIfDisposed();
            if (pin == null) throw new ArgumentNullException(nameof(pin));
            if (pin.IsDisposed) throw new ArgumentException("The pin is disposed.", nameof(pin));

            var point = new PinnedPoint(this, pin);
            _addedPoints.Add(point);
            Refresh();

            return point;
        }

        /// <summary>
        /// Adds the points between a number of equal parts. A longer line has wider parts.
        /// </summary>
        public IReadOnlyList<ActualPoint> Divide(int count)
        {
            ThrowIfDisposed();
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));

            var points = Enumerable.Range(1, count - 1).Select(i => new ActualPoint(
                this, new Location((float)i / count, LocationKind.Rate), PointOrigin.Added)).ToArray();
            _addedPoints.AddRange(points);
            Refresh();

            return points;
        }

        internal void Remove(Point point)
        {
            _addedPoints.Remove(point);
            point.Release();
            Refresh();
        }

        // Update --------------------
        // What follows the line can change it once more, and then hears of that as well before the line is settled.
        internal void Refresh()
        {
            _hasToRefresh = true;
            if (_isRefreshing || IsWaiting()) return;
            _isRefreshing = true;

            try
            {
                while (!IsDisposed && _hasToRefresh)
                {
                    _hasToRefresh = false;

                    if (Measure())
                    {
                        IsSettled = false;
                        _eventHub.Update(LineEvents.Points);
                    }

                    if (!IsDisposed && !IsSettled && !_hasToRefresh) Settle();
                }
            }
            finally
            {
                _isRefreshing = false;
                if (!IsDisposed && !IsSettled) Settle();
            }

            void Settle()
            {
                IsSettled = true;
                _eventHub.Update(LineEvents.Settled);
            }
        }

        // Returns whether anything is different from before.
        private bool Measure()
        {
            var path = FindPath();
            if (IsDisposed) return false;

            var places = GetPlaces(path);
            var hasSamePoints = places.Count == Points.Count;
            for (int i = 0; i < places.Count && hasSamePoints; i++) hasSamePoints = places[i].Point == Points[i];
            var isChanged = !hasSamePoints || path.Up != Path.Up || !path.Stops.SequenceEqual(Path.Stops);

            if (!hasSamePoints)
            {
                var points = places.Select(each => each.Point).ToArray();
                foreach (var point in Points.Except(points)) point.Leave();
                Points = Array.AsReadOnly(points);
            }

            foreach (var (point, place) in places) isChanged |= point.MoveTo(place);
            Path = path;

            return isChanged;
        }

        private protected virtual LinePath FindPath()
        {
            if (_isDetached) return Path;
            // A Node can belong to both lines, and only this one has heard of it by now.
            if (Parent is { _isRefreshing: false }) Parent.Refresh();

            var path = new LinePath(Segment);
            if (HasLengthOfParent(path)) return path;

            _isDetached = true;
            throw new InvalidOperationException(
                $"The line is {path.Length} long and its parent {Parent.Length}. From now on it stays where it was.");
        }

        private bool HasLengthOfParent(LinePath path) =>
            Parent == null
            || Math.Abs(path.Length - Parent.Length) <= Math.Max(LinePath.MinGap, path.Length * LengthTolerance);

        // Places --------------------
        private List<(Point Point, Place Place)> GetPlaces(LinePath path)
        {
            UpdateFollowPoints();
            var corners = UpdateCorners(path);
            var places = new List<(Point Point, Place Place)>();

            foreach (var point in Parent?.Points ?? Array.Empty<Point>())
                if (Follows(point)) Add(_followPoints[point]);
            foreach (var point in _addedPoints) Add(point);
            foreach (var point in _ends) Add(point);
            foreach (var point in corners) Add(point);

            return places;

            // Two points cannot have the same place. The first one gets it, so the line's own points come last.
            void Add(Point point)
            {
                if (!path.TryGetPlace(point.GetDistance(path), out var place)) return;

                var index = places.Count;
                while (index > 0 && places[index - 1].Place.Distance > place.Distance) index--;
                if (IsNear(index - 1) || IsNear(index)) return;
                places.Insert(index, (point, place));

                bool IsNear(int other) =>
                    other >= 0
                    && other < places.Count
                    && Math.Abs(places[other].Place.Distance - place.Distance) <= LinePath.MinGap;
            }
        }

        // Whether a point of the parent has its place on this line, too.
        private protected virtual bool Follows(Point point) => true;

        private void UpdateFollowPoints()
        {
            if (Parent == null) return;

            foreach (var point in _followPoints.Values.Where(point => point.Parent.IsDisposed).ToArray())
            {
                _followPoints.Remove(point.Parent);
                point.Release();
            }

            foreach (var point in Parent.Points)
                if (!_followPoints.ContainsKey(point)) _followPoints.Add(point, new FollowPoint(this, point));
        }

        // A corner keeps its point as long as its Node is on the path, even while the path goes straight through it.
        private List<ActualPoint> UpdateCorners(LinePath path)
        {
            var points = new List<ActualPoint>();
            if (path.IsEmpty) return points;

            foreach (var corner in _corners.Where(corner => !path.HasNode(corner.Node)).ToArray())
            {
                _corners.Remove(corner);
                corner.Point.Release();
            }

            for (int i = 1; i < path.Stops.Count - 1; i++)
            {
                var node = path.GetNode(i);
                if (node == null) continue;
                var point = _corners.FirstOrDefault(each => each.Node == node && !points.Contains(each.Point)).Point;

                if (point == null)
                {
                    point = new ActualPoint(this, default, PointOrigin.Corner);
                    _corners.Add((node, point));
                }

                point.SetLocation(new Location(path.Stops[i].Distance));
                points.Add(point);
            }

            return points;
        }

        // Lifetime --------------------
        private protected void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Line));
        }

        private protected virtual void OnDisposed() { }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            Segment.EventHub.Disconnect(this);
            foreach (var source in _sources) source.EventHub.Disconnect(this);
            _eventHub.Dispose();
            OnDisposed();

            foreach (var point in _followPoints.Values.Concat(_addedPoints).Concat(_ends).ToArray()) point.Release();
            foreach (var corner in _corners) corner.Point.Release();
            (Path, Points) = (LinePath.Empty, Array.Empty<Point>());
        }
    }
}
