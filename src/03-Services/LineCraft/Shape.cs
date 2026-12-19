using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A bar that follows a line with one section. It is drawn again whenever the line or one of its settings changes.
    /// On its sides the V of the texture goes along the line and the U around the section, both as long as they are.
    /// </summary>
    public class Shape : IDrawing
    {
        // Front --------------------
        // Mesh
        public Line Line { get; }
        /// <summary>
        /// The mesh, which belongs to the Shape. It has no Polys as long as the line has no length, and other changes of
        /// it last until the Shape is drawn again.
        /// </summary>
        public Element Element => _bar.Element;

        // Settings
        public Section Section
        {
            get => _section;
            set => Set(ref _section, value ?? throw new ArgumentNullException(nameof(value)));
        }
        /// <summary>
        /// How the bar gets around the corners of the line, apart from those that have a setting of their own.
        /// </summary>
        public Corner Corner
        {
            get => _corner;
            set => Set(ref _corner, value ?? throw new ArgumentNullException(nameof(value)));
        }
        /// <summary>
        /// The material number of all Faces.
        /// </summary>
        public int Material
        {
            get => _material;
            set => Set(ref _material, value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)));
        }
        /// <summary>
        /// How far the bar goes on before the start of the line.
        /// </summary>
        public float StartReach
        {
            get => _startReach;
            set => Set(ref _startReach, CheckReach(value));
        }
        /// <summary>
        /// How far the bar goes on behind the end of the line.
        /// </summary>
        public float EndReach
        {
            get => _endReach;
            set => Set(ref _endReach, CheckReach(value));
        }

        /// <summary>
        /// At which points of the line the mesh has edges around the bar. Without a condition it has them at every point,
        /// and at the ends and corners it always has. It is asked again whenever the bar is drawn.
        /// </summary>
        public Func<Point, bool> HasSeamAt
        {
            get => _hasSeamAt;
            set => Set(ref _hasSeamAt, value);
        }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly Structure _structure;
        private readonly Blueprint _blueprint;
        private readonly Dictionary<Point, Corner> _corners = new();
        private Bar _bar;
        private Section _section;
        private Corner _corner = Corner.Mitered;
        private int _material;
        private float _startReach;
        private float _endReach;
        private Func<Point, bool> _hasSeamAt;


        // Content --------------------
        // Construction
        internal Shape(Structure structure, Blueprint blueprint, Line line, Section section)
        {
            _section = section ?? throw new ArgumentNullException(nameof(section));
            (_structure, _blueprint, Line) = (structure, blueprint, line);
            _bar = new Bar(structure.Model.CreateElement());

            line.EventHub.Connect(this)
                .OnUpdatedWhen(LineEvents.Points, () => structure.Redraw(this)).OnDisposing(Dispose);
        }

        // Settings
        /// <summary>
        /// Gives one corner a setting of its own, and null takes it back. The setting is kept while the line goes
        /// straight through the point.
        /// </summary>
        public void SetCorner(Point point, Corner corner)
        {
            ThrowIfDisposed();
            if (point == null) throw new ArgumentNullException(nameof(point));
            if (point.Line != Line) throw new ArgumentException("The point is not on the line.", nameof(point));

            if (corner == null) _corners.Remove(point);
            else _corners[point] = corner;
            _structure.Redraw(this);
        }

        private Corner GetCorner(Point point) => _corners.TryGetValue(point, out var corner) ? corner : Corner;

        private static float CheckReach(float value) =>
            value >= 0f && !float.IsInfinity(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));

        private void Set<T>(ref T field, T value)
        {
            ThrowIfDisposed();
            if (EqualityComparer<T>.Default.Equals(field, value)) return;

            field = value;
            _structure.Redraw(this);
        }

        // Mesh
        void IDrawing.Draw()
        {
            if (Element.IsDisposed) _bar = new Bar(_structure.Model.CreateElement());

            var places = GetPlaces();
            var parts = places.Length == 0
                ? Array.Empty<BarPart>()
                : new BarShape(places, Section, GetCorner, Line.Up, StartReach, EndReach).Parts;
            _bar.Update(parts, Material);
        }

        // Where the bar has edges around it. The bends of a curve have no points.
        private (Place Place, Point Point)[] GetPlaces()
        {
            var last = Line.Points.Count - 1;
            var points = Line.Points.Where((point, i) =>
                i == 0 || i == last || point.IsCorner || HasSeamAt == null || HasSeamAt(point)).ToArray();
            var distances = new HashSet<float>(points.Select(point => point.Distance));
            var bends = Line.Path.Stops.Where(stop => stop.IsBend && !distances.Contains(stop.Distance));

            return points.Select(point => (point.Place, Point: point))
                .Concat(bends.Select(stop => (Place: stop, Point: (Point)null)))
                .OrderBy(each => each.Place.Distance).ToArray();
        }

        // Lifetime
        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Shape));
        }

        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            Line.EventHub.Disconnect(this);
            _blueprint.Remove(this);
            _structure.Remove(Element);
        }
    }
}
