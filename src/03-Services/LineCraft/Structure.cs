using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// The meshes that a Rule makes of some lines, in a Model. However many of them follow a change, the Model reports
    /// it once.
    /// </summary>
    public class Structure : IDisposable
    {
        // Front
        public Model Model { get; }
        /// <summary>
        /// The lines that everything else follows. They do not belong to the structure.
        /// </summary>
        public IReadOnlyList<Line> Axes { get; }
        public Blueprint Blueprint { get; }
        public bool IsDisposed { get; private set; }

        // Internal
        // Every line that something in the structure follows.
        private readonly HashSet<Line> _lines = new();
        private readonly List<Action> _followers = new();
        private readonly HashSet<Shape> _changed = new();
        private readonly List<Element> _removed = new();
        private bool _isSettling;
        private int _depth;


        // Content --------------------
        // Construction
        public Structure(Model model, Rule rule, params Line[] axes)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (model.IsDisposed) throw new ObjectDisposedException(nameof(Model));
            Blueprint.CheckBaseLines(axes);

            Axes = Array.AsReadOnly(axes.ToArray());
            Blueprint = new Blueprint(this, null, axes);
            model.EventHub.Connect(this).OnDisposing(Dispose);
            foreach (var axis in axes) Watch(axis);

            try
            {
                Blueprint.Rule = rule;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Lines
        internal void Watch(Line line)
        {
            if (!_lines.Add(line)) return;

            line.EventHub.Connect(this)
                .OnUpdatedWhen(LineEvents.Settled, Settle).OnDisposing(() => _lines.Remove(line));
        }

        internal IDisposable Follow(Action action)
        {
            _followers.Add(action);
            return new Handle(() => _followers.Remove(action));
        }

        // Meshes --------------------
        /// <summary>
        /// Groups changes until the returned scope is disposed, so that the meshes are drawn and reported once.
        /// </summary>
        public IDisposable Edit()
        {
            _depth++;
            return new Handle(() =>
            {
                _depth--;
                Settle();
            });
        }

        internal void Redraw(Shape shape)
        {
            _changed.Add(shape);
            Settle();
        }

        internal void Remove(Element element)
        {
            _removed.Add(element);
            Settle();
        }

        // Lines tell each other first, and the meshes follow when all of them are at their places.
        private void Settle()
        {
            if (IsDisposed || _isSettling || _depth > 0 || _lines.Any(line => !line.IsSettled)) return;

            _isSettling = true;

            try
            {
                // A Node can belong to several axes, and only the first of them has heard of it by now.
                foreach (var axis in Axes.Where(axis => axis.Parent == null)) axis.Refresh();
                foreach (var action in _followers.ToArray()) action();
            }
            finally
            {
                _isSettling = false;
            }

            Draw();
        }

        private void Draw()
        {
            if (_changed.Count == 0 && _removed.Count == 0) return;

            using (Model.Edit())
            {
                // What somebody changes when a mesh reports is drawn after this.
                var (changed, removed) = (_changed.ToArray(), _removed.ToArray());
                _changed.Clear();
                _removed.Clear();

                foreach (var shape in changed.Where(shape => !shape.IsDisposed)) shape.Draw();
                foreach (var element in removed) element.Dispose();
            }
        }

        // Lifetime
        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            Model.EventHub.Disconnect(this);
            foreach (var line in _lines.ToArray()) line.EventHub.Disconnect(this);
            Blueprint.Dispose();

            // The meshes have already ended together with their Model.
            if (!Model.IsDisposed) Draw();
        }
    }
}
