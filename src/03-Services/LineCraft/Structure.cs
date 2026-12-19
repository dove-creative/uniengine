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
    public class Structure : IEventSubject<StructureEvents>, IDisposable
    {
        // Front
        public Model Model { get; }
        /// <summary>
        /// The lines that everything else follows. They do not belong to the structure.
        /// </summary>
        public IReadOnlyList<Line> Axes { get; }
        public Blueprint Blueprint { get; }
        /// <summary>
        /// The models of all Blueprints. Each one stays the same object as long as it has its place.
        /// </summary>
        public IReadOnlyList<Prop> Props { get; }

        // Property
        public bool IsDisposed { get; private set; }
        public IEventHub<StructureEvents> EventHub => _eventHub;

        // Internal
        // Every line that something in the structure follows.
        private readonly EventHub<StructureEvents> _eventHub;
        private readonly HashSet<Line> _lines = new();
        private readonly List<Follower> _followers = new();
        private readonly List<Prop> _props = new();
        private readonly HashSet<IDrawing> _changed = new();
        private readonly List<Element> _removed = new();
        private bool _hasNewProps;
        private bool _isSettling;
        private int _depth;

        private class Follower
        {
            public Action Action;
            public bool IsRemoved;
        }


        // Content --------------------
        // Construction
        public Structure(Model model, Rule rule, params Line[] axes) : this(model, rule, axes, null) { }

        /// <summary>
        /// Gives every axis a name, by which the Rule can find it.
        /// </summary>
        public Structure(Model model, Rule rule, (string Name, Line Line) axis, params (string Name, Line Line)[] others)
            : this(model, rule, others.Prepend(axis).ToArray()) { }

        /// <summary>
        /// Takes all of the axes with their names at once, such as those of SdlLines.
        /// </summary>
        public Structure(Model model, Rule rule, IReadOnlyList<(string Name, Line Line)> axes)
            : this(
                model,
                rule,
                axes?.Select(axis => axis.Line).ToArray(),
                axes?.Select(axis => axis.Name).ToArray()) { }

        private Structure(Model model, Rule rule, Line[] axes, string[] names)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (model.IsDisposed) throw new ObjectDisposedException(nameof(Model));
            Blueprint.CheckBaseLines(axes, names);

            _eventHub = new EventHub<StructureEvents>(this);
            Axes = Array.AsReadOnly(axes.ToArray());
            Props = _props.AsReadOnly();
            Blueprint = new Blueprint(this, null, axes, names);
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
            var follower = new Follower { Action = action };
            _followers.Add(follower);

            return new Handle(() =>
            {
                follower.IsRemoved = true;
                _followers.Remove(follower);
            });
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

        internal void Redraw(IDrawing drawing)
        {
            _changed.Add(drawing);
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
                RunFollowers();
            }
            finally
            {
                _isSettling = false;
            }

            Draw();
        }

        // Each of them once, with those that the others register or remove on the way.
        private void RunFollowers()
        {
            var done = new HashSet<Follower>();

            while (true)
            {
                var followers = _followers.Where(done.Add).ToArray();
                if (followers.Length == 0) return;

                foreach (var follower in followers)
                    if (!follower.IsRemoved) follower.Action();
            }
        }

        private void Draw()
        {
            if (_changed.Count > 0 || _removed.Count > 0)
            {
                using (Model.Edit())
                {
                    // What somebody changes when a mesh reports is drawn after this.
                    var (changed, removed) = (_changed.ToArray(), _removed.ToArray());
                    _changed.Clear();
                    _removed.Clear();

                    foreach (var drawing in changed.Where(drawing => !drawing.IsDisposed)) drawing.Draw();
                    foreach (var element in removed) element.Dispose();
                }
            }

            if (!_hasNewProps || IsDisposed) return;
            _hasNewProps = false;
            _eventHub.Update(StructureEvents.Props);
        }

        // Props
        internal void Add(Prop prop)
        {
            _props.Add(prop);
            ReportProps();
        }

        internal void Remove(Prop prop)
        {
            _props.Remove(prop);
            ReportProps();
        }

        internal void ReportProps()
        {
            _hasNewProps = true;
            Settle();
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
            _eventHub.Dispose();
        }
    }
}
