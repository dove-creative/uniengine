using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// What a Rule makes of some lines: Support Lines beside them, Shapes along them, Surfaces between them, Areas
    /// inside of them, Props and further Blueprints. All of it belongs to the Blueprint and follows the lines.
    /// </summary>
    public class Blueprint : IDisposable
    {
        // Front --------------------
        // Contents
        /// <summary>
        /// The lines that the Blueprint was given. The first one is at its own place. The others count from their
        /// start, which is put on the start of the first one.
        /// </summary>
        public IReadOnlyList<Line> BaseLines { get; }
        public IReadOnlyList<Line> SupportLines { get; }
        public IReadOnlyList<Shape> Shapes { get; }
        public IReadOnlyList<Surface> Surfaces { get; }
        public IReadOnlyList<Area> Areas { get; }
        public IReadOnlyList<Prop> Props { get; }
        public IReadOnlyList<Blueprint> Children { get; }

        // Rule
        /// <summary>
        /// Another Rule removes everything that this one made, and starts from the beginning.
        /// </summary>
        public Rule Rule
        {
            get => _rule;
            set
            {
                ThrowIfDisposed();
                _rule = value ?? throw new ArgumentNullException(nameof(value));
                using (_structure.Edit()) Build();
            }
        }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly Structure _structure;
        private readonly Blueprint _parent;
        // In the order of the Base Lines, or nothing when they have no names.
        private readonly string[] _names;
        private readonly List<Line> _supportLines = new();
        private readonly List<Shape> _shapes = new();
        private readonly List<Surface> _surfaces = new();
        private readonly List<Area> _areas = new();
        private readonly List<Prop> _props = new();
        private readonly List<Blueprint> _children = new();
        private Rule _rule;
        private Scope _contents = new();
        // Where the things that are made now belong.
        private Scope _scope;


        // Content --------------------
        // Construction
        internal Blueprint(Structure structure, Blueprint parent, Line[] baseLines, string[] names)
        {
            (_structure, _parent, _scope) = (structure, parent, _contents);
            (BaseLines, _names) = (Array.AsReadOnly(baseLines.ToArray()), names);
            SupportLines = _supportLines.AsReadOnly();
            Shapes = _shapes.AsReadOnly();
            Surfaces = _surfaces.AsReadOnly();
            Areas = _areas.AsReadOnly();
            Props = _props.AsReadOnly();
            Children = _children.AsReadOnly();

            foreach (var line in BaseLines) line.EventHub.Connect(this).OnDisposing(Dispose);
        }

        private void Build()
        {
            _contents.Dispose();
            _scope = _contents = new Scope();
            MakeIn(_contents, () => _rule.Build(this));
        }

        // Lines --------------------
        /// <summary>
        /// Finds the Base Line that was given with a name.
        /// </summary>
        public Line GetBaseLine(string name) =>
            FindBaseLine(name) ?? throw new ArgumentException($"There is no Base Line '{name}'.", nameof(name));

        internal Line FindBaseLine(string name)
        {
            var index = _names == null ? -1 : Array.IndexOf(_names, name);
            return index < 0 ? null : BaseLines[index];
        }

        /// <summary>
        /// Makes a line beside another one, through all of the given points together: the ways from the start of each
        /// Base Line to its point add up. It follows the points of the parent, and is always as long.
        /// </summary>
        public Line AddLine(Line parent, params Point[] points)
        {
            Check(parent, nameof(parent));
            return AddLine(parent, points, null, null);
        }

        /// <summary>
        /// Makes a line like AddLine, but only for the part of the parent between two of its points. It follows the
        /// points of the parent that lie between them, and has no length while the second one does not lie behind the
        /// first.
        /// </summary>
        public Line AddPart(Line parent, Point from, Point to, params Point[] points)
        {
            Check(parent, nameof(parent));
            CheckEnd(from, nameof(from));
            CheckEnd(to, nameof(to));
            if (from == to) throw new ArgumentException("A part needs two different points.", nameof(to));
            return AddLine(parent, points, from, to);

            void CheckEnd(Point point, string name)
            {
                if (point == null) throw new ArgumentNullException(name);
                if (point.Line != parent || point.IsDisposed)
                    throw new ArgumentException("The point has to be on the parent.", name);
            }
        }

        private Line AddLine(Line parent, Point[] points, Point from, Point to)
        {
            if (points == null) throw new ArgumentNullException(nameof(points));
            if (points.Any(point => point == null || point.IsDisposed))
                throw new ArgumentException("The points must exist.", nameof(points));
            foreach (var point in points) _structure.Watch(point.Line);

            var line = Add(new SupportLine(this, parent, points.ToArray(), from, to), _supportLines);
            _structure.Watch(line);

            return line;
        }

        /// <summary>
        /// Adds a point to any line. Unlike one that is added directly, it ends together with the other contents.
        /// </summary>
        public ActualPoint AddPoint(Line line, Location location)
        {
            Check(line, nameof(line));
            var point = line.AddPoint(location);
            _scope.Add(point);

            return point;
        }

        internal LinePath FindPath(Line parent, IReadOnlyList<Point> through)
        {
            var isReady = through.All(point => point.IsActive)
                && !parent.Path.IsEmpty
                && !BaseLines[0].Path.IsEmpty;
            if (!isReady) return LinePath.Empty;

            var first = GetStart(BaseLines[0]);
            var start = first;
            foreach (var point in through)
                start += point.Position - (BaseLines.Contains(point.Line) ? GetStart(point.Line) : first);

            return parent.Path.MoveTo(start, GetFrame(parent, parent.Path.Stops[0].Direction, through).Y);

            static Vector3 GetStart(Line line) => line.Path.Stops[0].Position;
        }

        // How a bar beside a line lies, in the direction that it has somewhere. The first two Base Lines span the
        // front, and X points out of it. The others are seen together with the first one.
        internal Frame GetFrame(Line line, Vector3 along, IEnumerable<Point> through)
        {
            if (BaseLines.Count > 1 && BaseLines.Contains(line))
            {
                var isFirst = line == BaseLines[0];
                var other = BaseLines[isFirst ? 1 : 0];
                var beside = through.FirstOrDefault(point => point.Line == other)?.Direction
                    ?? other.Path.Stops.FirstOrDefault().Direction;
                var outward = isFirst ? Vector3.Cross(beside, along) : Vector3.Cross(along, beside);
                if (outward.LengthSquared() > 1e-6f) return new Frame(along, outward);
            }

            return Frame.Upright(along, line.Up);
        }

        // How far a bar along one of the Base Lines has to go on at an end of it, to fill the corners with those along
        // the others. The points say where the bar stands on each of them.
        internal float GetReach(int index, Point[] points, Point end, float side, Func<int, Section> getSection)
        {
            var crossing = points.ToArray();
            crossing[index] = end;
            var reach = 0f;

            for (int i = 0; i < BaseLines.Count; i++)
            {
                if (i == index || getSection(i) == null) continue;
                var frame = GetFrame(BaseLines[i], crossing[i].Direction, crossing);
                reach = Math.Max(reach, frame.GetRange(getSection(i), end.Direction * side).Max);
            }

            return reach;
        }

        // Shapes, sheets, props and children --------------------
        /// <summary>
        /// Makes a bar along a line.
        /// </summary>
        public Shape AddShape(Line line, Section section)
        {
            Check(line, nameof(line));
            var shape = Add(new Shape(_structure, this, line, section), _shapes);
            _structure.Redraw(shape);

            return shape;
        }

        /// <summary>
        /// Fills the area between two lines that go the same way, as it is seen from above. They start and end beside
        /// each other, at any distance, and may also meet.
        /// </summary>
        public Surface AddSurface(Line left, Line right)
        {
            Check(left, nameof(left));
            Check(right, nameof(right));
            if (left == right) throw new ArgumentException("A surface lies between two lines.", nameof(right));
            var surface = Add(new Surface(_structure, this, left, right), _surfaces);
            _structure.Redraw(surface);

            return surface;
        }

        /// <summary>
        /// Fills the inside of a line that comes back to its start, as it is seen from above. A route around several
        /// segments makes such a line.
        /// </summary>
        public Area AddArea(Line border)
        {
            Check(border, nameof(border));
            var area = Add(new Area(_structure, this, border), _areas);
            _structure.Redraw(area);

            return area;
        }

        /// <summary>
        /// Puts a model somewhere. It stays there until it is moved, so a Rule does that in OnSettled.
        /// </summary>
        public Prop AddProp(string modelPath)
        {
            ThrowIfDisposed();
            var prop = Add(new Prop(_structure, this, modelPath), _props);
            _structure.Add(prop);

            return prop;
        }

        /// <summary>
        /// Lets another Rule go on with some of the lines.
        /// </summary>
        public Blueprint AddChild(Rule rule, params Line[] lines) => AddChild(rule, lines, null);

        /// <summary>
        /// Gives every line a name, by which the other Rule can find it.
        /// </summary>
        public Blueprint AddChild(Rule rule, (string Name, Line Line) line, params (string Name, Line Line)[] others) =>
            AddChild(
                rule,
                others.Prepend(line).Select(each => each.Line).ToArray(),
                others.Prepend(line).Select(each => each.Name).ToArray());

        private Blueprint AddChild(Rule rule, Line[] lines, string[] names)
        {
            ThrowIfDisposed();
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            CheckBaseLines(lines, names);
            foreach (var line in lines) _structure.Watch(line);

            var child = Add(new Blueprint(_structure, this, lines, names), _children);

            try
            {
                child.Rule = rule;
            }
            catch
            {
                child.Dispose();
                throw;
            }

            return child;
        }

        internal static void CheckBaseLines(Line[] lines, string[] names)
        {
            if (lines == null) throw new ArgumentNullException(nameof(lines));
            if (lines.Length == 0) throw new ArgumentException("A Blueprint needs a line.", nameof(lines));
            if (lines.Any(line => line == null || line.IsDisposed) || lines.Distinct().Count() != lines.Length)
                throw new ArgumentException("The lines must exist and be different.", nameof(lines));
            if (names != null && (names.Any(string.IsNullOrWhiteSpace) || names.Distinct().Count() != names.Length))
                throw new ArgumentException("Every line needs a name of its own.", nameof(names));
        }

        // Changes --------------------
        /// <summary>
        /// Runs the code for each point that the line has, and for each one that it gets later. What the code makes
        /// for a point ends when the line does not have the point any more.
        /// </summary>
        public void ForEach(Line line, Action<Point> action)
        {
            Check(line, nameof(line));
            if (action == null) throw new ArgumentNullException(nameof(action));

            var loop = new PointLoop(line, action, MakeIn);
            _scope.Add(loop);
            loop.Update();
        }

        // Keeps something for each of the keys that were given last.
        internal ScopeMap<TKey, TItem> KeepEach<TKey, TItem>(Func<TKey, TItem> make)
        {
            var map = new ScopeMap<TKey, TItem>(make, MakeIn);
            _scope.Add(map);

            return map;
        }

        /// <summary>
        /// Runs the code after each change, when all lines are at their places and before the Shapes are drawn. The
        /// first time comes after the Rule.
        /// </summary>
        public void OnSettled(Action action)
        {
            ThrowIfDisposed();
            if (action == null) throw new ArgumentNullException(nameof(action));
            _scope.Add(_structure.Follow(action));
        }

        // Contents --------------------
        private T Add<T, TItem>(T item, List<TItem> items) where T : TItem where TItem : IDisposable
        {
            items.Add(item);
            _scope.Add(item);

            return item;
        }

        // Called by the contents when they end.
        internal void Remove(Line line) => _supportLines.Remove(line);
        internal void Remove(Shape shape) => _shapes.Remove(shape);
        internal void Remove(Surface surface) => _surfaces.Remove(surface);
        internal void Remove(Area area) => _areas.Remove(area);
        internal void Remove(Prop prop) => _props.Remove(prop);
        private void Remove(Blueprint child) => _children.Remove(child);

        private void MakeIn(Scope scope, Action make)
        {
            var previous = _scope;
            _scope = scope;

            try
            {
                make();
            }
            catch
            {
                scope.Dispose();
                throw;
            }
            finally
            {
                _scope = previous;
            }
        }

        // Lifetime --------------------
        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Blueprint));
        }

        private void Check(Line line, string name)
        {
            ThrowIfDisposed();
            if (line == null) throw new ArgumentNullException(name);
            if (line.IsDisposed) throw new ArgumentException("The line is disposed.", name);
            _structure.Watch(line);
        }

        /// <summary>
        /// Removes the Blueprint with everything that it made. The structure ends together with its own Blueprint.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            foreach (var line in BaseLines) line.EventHub.Disconnect(this);
            using (_structure.Edit()) _contents.Dispose();

            if (_parent == null) _structure.Dispose();
            else _parent.Remove(this);
        }
    }
}
