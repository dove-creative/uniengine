using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// What a Rule makes of some lines: Support Lines beside them, Shapes along them, and further Blueprints. All of it
    /// belongs to the Blueprint and follows the lines.
    /// </summary>
    public class Blueprint : IDisposable
    {
        // Front --------------------
        // Contents
        /// <summary>
        /// The lines that the Blueprint was given. The first one is at its own place. The others count from their start,
        /// which is put on the start of the first one.
        /// </summary>
        public IReadOnlyList<Line> BaseLines { get; }
        public IReadOnlyList<Line> SupportLines { get; }
        public IReadOnlyList<Shape> Shapes { get; }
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
        private readonly List<Line> _supportLines = new();
        private readonly List<Shape> _shapes = new();
        private readonly List<Blueprint> _children = new();
        private Rule _rule;
        private Scope _contents = new();
        // Where the things that are made now belong.
        private Scope _scope;


        // Content --------------------
        // Construction
        internal Blueprint(Structure structure, Blueprint parent, IEnumerable<Line> baseLines)
        {
            (_structure, _parent, _scope) = (structure, parent, _contents);
            BaseLines = Array.AsReadOnly(baseLines.ToArray());
            SupportLines = _supportLines.AsReadOnly();
            Shapes = _shapes.AsReadOnly();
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
        /// Makes a line beside another one, through all of the given points together: the ways from the start of each Base
        /// Line to its point add up. It follows the points of the parent, and is always as long.
        /// </summary>
        public Line AddLine(Line parent, params Point[] points)
        {
            Check(parent, nameof(parent));
            if (points == null) throw new ArgumentNullException(nameof(points));
            if (points.Any(point => point == null || point.IsDisposed))
                throw new ArgumentException("The points must exist.", nameof(points));
            foreach (var point in points) _structure.Watch(point.Line);

            var line = Add(new SupportLine(this, parent, points.ToArray()), _supportLines);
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

        // How a bar beside a line lies, in the direction that it has somewhere. The first two Base Lines span the front,
        // and X points out of it. The others are seen together with the first one.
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

        // Shapes and children --------------------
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
        /// Lets another Rule go on with some of the lines.
        /// </summary>
        public Blueprint AddChild(Rule rule, params Line[] lines)
        {
            ThrowIfDisposed();
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            CheckBaseLines(lines);
            foreach (var line in lines) _structure.Watch(line);

            var child = Add(new Blueprint(_structure, this, lines), _children);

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

        internal static void CheckBaseLines(Line[] lines)
        {
            if (lines == null) throw new ArgumentNullException(nameof(lines));
            if (lines.Length == 0) throw new ArgumentException("A Blueprint needs a line.", nameof(lines));
            if (lines.Any(line => line == null || line.IsDisposed) || lines.Distinct().Count() != lines.Length)
                throw new ArgumentException("The lines must exist and be different.", nameof(lines));
        }

        // Changes --------------------
        /// <summary>
        /// Runs the code for each point that the line has, and for each one that it gets later. What the code makes for a
        /// point ends when the line does not have the point any more.
        /// </summary>
        public void ForEach(Line line, Action<Point> action)
        {
            Check(line, nameof(line));
            if (action == null) throw new ArgumentNullException(nameof(action));

            var loop = new PointLoop(line, action, MakeIn);
            _scope.Add(loop);
            loop.Update();
        }

        /// <summary>
        /// Runs the code after each change, when all lines are at their places and before the Shapes are drawn. The first
        /// time comes after the Rule.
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
