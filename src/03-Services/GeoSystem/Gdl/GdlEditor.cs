using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.GeoSystem.Gdl
{
    /// <summary>
    /// Edits points and lines with the sentences of GDL, such as MOVE p TO (1, 2). Either all of a text is done or
    /// nothing of it, and Undo goes back one text. What the sentences make belongs to the caller. The editor only ends
    /// what a text or an Undo has removed.
    /// </summary>
    public class GdlEditor<TPosition> : IDisposable
    {
        // Front --------------------
        public GdlSpace<TPosition> Space => _network.Space;
        /// <summary>
        /// Everything that was run and not undone, one sentence after another. Run in this order, they make the same
        /// again. What was selected or clicked has its name there, and names that came by themselves are comments.
        /// </summary>
        public IReadOnlyList<string> Sentences { get; }
        /// <summary>
        /// The names that mean something that is still there. They last as long as the editor.
        /// </summary>
        public IReadOnlyCollection<string> Names => _network.Names.ToArray();
        /// <summary>
        /// False as well when someone else has disposed, locked or connected in another way what the last text changed.
        /// </summary>
        public bool CanUndo => !IsDisposed && _history.Count > 0 && _history[^1].CanTakeBack();

        // Events
        /// <summary>
        /// Raised for each point and line that a text or an Undo has put into the network. Like Removed and Changed, it
        /// comes when everything is done, so that the editor can be used again.
        /// </summary>
        public event Action<object> Added;
        /// <summary>
        /// Raised for each point and line that is not there any more. It is still alive, but not connected.
        /// </summary>
        public event Action<object> Removed;
        /// <summary>
        /// Raised after each text and each Undo, behind Removed and Added.
        /// </summary>
        public event Action Changed;

        // Property
        /// <summary>
        /// Whether a text or an Undo is at work, so that the editor cannot be used. Whoever hears of a change and only
        /// wants to see the result can wait for Changed. It does not come when nothing is different in the end.
        /// </summary>
        public bool IsEditing { get; private set; }
        public bool IsDisposed { get; private set; }

        // Control --------------------
        /// <summary>
        /// Tells the points, lines and handles that the word selected stands for.
        /// </summary>
        public Func<IEnumerable<object>> Selection
        {
            get => _network.Selection;
            set => _network.Selection = value;
        }
        /// <summary>
        /// Tells what is there besides what the editor made. A line does not know which points are attached to it, so
        /// they are looked for here as well when it is split or dropped.
        /// </summary>
        public Func<IEnumerable<object>> Others
        {
            get => _network.Others;
            set => _network.Others = value;
        }
        /// <summary>
        /// How many texts can be undone. What was removed stays in memory as long as it can come back.
        /// </summary>
        public int HistoryLimit
        {
            get => _historyLimit;
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
                Edit(() =>
                {
                    _historyLimit = value;
                    Trim();
                });
            }
        }

        // Internal
        internal NetworkNodeFactory<TPosition> NodeFactory => _network.NodeFactory;
        internal NetworkSegmentFactory<TPosition> SegmentFactory => _network.SegmentFactory;
        private readonly GdlNetwork<TPosition> _network;
        private readonly List<GdlChange<TPosition>> _history = new();
        private readonly List<string> _sentences = new();
        private int _historyLimit = 100;


        // Content --------------------
        // Construction
        public GdlEditor(GdlSpace<TPosition> space)
            : this(new GdlNetwork<TPosition>(
                space ?? throw new ArgumentNullException(nameof(space)),
                (Detection<TPosition> detection, out INode<TPosition> point) =>
                    space.TryCreatePoint(detection.Position, out point),
                space.TryCreateLine)) { }

        // Runs the clicks of a Creator that has factories of its own. Nobody can write to it or go back there, so it
        // keeps nothing.
        internal GdlEditor(NetworkNodeFactory<TPosition> nodeFactory, NetworkSegmentFactory<TPosition> segmentFactory)
            : this(new GdlNetwork<TPosition>(null, nodeFactory, segmentFactory)) => _historyLimit = 0;

        private GdlEditor(GdlNetwork<TPosition> network) =>
            (_network, Sentences) = (network, _sentences.AsReadOnly());

        // Query
        /// <summary>
        /// Finds what a name means. It is empty when there is no such thing, and has several ones for a bundle.
        /// </summary>
        public IReadOnlyList<object> Find(string name) => _network
            .Find(name ?? throw new ArgumentNullException(nameof(name)))
            .Select(thing => thing is GdlHandle<TPosition> handle ? handle.Find() : thing).ToArray();

        /// <summary>
        /// The name of a single point, line or value, or null when it has none. A bundle does not count.
        /// </summary>
        public string GetName(object thing) =>
            _network.GetName(thing ?? throw new ArgumentNullException(nameof(thing)));

        /// <summary>
        /// Finds names that nothing has had yet, such as p4 and p5 for p. A tool that writes a text of its own gives
        /// them to what it makes there.
        /// </summary>
        public IReadOnlyList<string> FindFreeNames(string letter, int count) => _network
            .FindFreeNames(letter ?? throw new ArgumentNullException(nameof(letter))).Take(count).ToArray();

        /// <summary>
        /// Finds the lines that a name means as one way, each in the direction in which it goes on from the one before.
        /// It is empty when the name means anything else, or lines that do not follow each other.
        /// </summary>
        public IReadOnlyList<ISegmentView> FindWay(string name) =>
            _network.FindWay(name ?? throw new ArgumentNullException(nameof(name)));

        /// <summary>
        /// Finds the points that are attached to a line. A line does not know them, so these are the ones that the
        /// editor made, that have a name, or that Others tells of.
        /// </summary>
        public IReadOnlyList<INode<TPosition>> FindAttached(IReadOnlySegment<TPosition> line) =>
            _network.FindAttached(line ?? throw new ArgumentNullException(nameof(line)));

        internal bool IsGone(object thing) => _network.IsGone(thing);

        // Editing --------------------
        /// <summary>
        /// Runs all sentences of a text.
        /// </summary>
        /// <exception cref="GdlException">A sentence is wrong or cannot be done. Nothing has changed then.</exception>
        public void Run(string text)
        {
            ThrowIfNotReady();
            var sentences = GdlParser<TPosition>.Read(text, Space);
            if (sentences.Count > 0) Run(sentences, null, null);
        }

        /// <summary>
        /// Runs the sentences of a click. Returns false when they cannot be done.
        /// </summary>
        /// <param name="sentences">What the click says.</param>
        /// <param name="completed">Called when everything is there, before anybody else hears of it.</param>
        /// <param name="takenBack">Called when the click is undone.</param>
        internal bool TryRun(
            IReadOnlyList<GdlSentence<TPosition>> sentences, Action completed, Action takenBack)
        {
            GdlException refusal = null;
            Run(sentences, completed, takenBack, error => refusal = error);

            return refusal == null;
        }

        // Runs what a tool says. Nothing has changed when it throws before the call of completed.
        internal void Run(
            IReadOnlyList<GdlSentence<TPosition>> sentences,
            Action completed,
            Action takenBack,
            Action<GdlException> refused = null)
        {
            ThrowIfNotReady();
            Prepare();

            GdlChange<TPosition> change = null;
            try
            {
                Edit(() =>
                {
                    change = Execute(sentences, takenBack, refused);
                    if (change == null) return;

                    _history.Add(change);
                    _sentences.AddRange(change.Log);
                    completed?.Invoke();
                });
            }
            finally
            {
                if (change != null) Notify(change.Removed, change.Added, Trim);
            }
        }

        // Returns null for a refusal that somebody wants to hear of.
        private GdlChange<TPosition> Execute(
            IReadOnlyList<GdlSentence<TPosition>> sentences, Action takenBack, Action<GdlException> refused)
        {
            var change = new GdlChange<TPosition>(_network, takenBack);
            try
            {
                foreach (var sentence in sentences) change.Run(sentence);
                if (FindFault(change.Touched) is { } fault) throw change.Fail(fault);
                if (_historyLimit > 0) change.Complete();
                return change;
            }
            catch (GdlException error) when (refused != null)
            {
                TakeBack(error);
                refused(error);
                return null;
            }
            catch (Exception error)
            {
                TakeBack(error);
                // The domain refuses what a sentence asks for, such as to move something that is locked.
                if (refused == null && error is InvalidOperationException or ArgumentException)
                    throw new GdlException(error.Message, change.Token.Line, change.Token.Column, error);
                throw;
            }

            void TakeBack(Exception error)
            {
                try { change.TakeBack(error); }
                finally { change.EndCreated(); }
            }
        }

        /// <summary>
        /// Takes back the last text. Returns false and changes nothing when there is none, or when CanUndo is false.
        /// </summary>
        public bool Undo()
        {
            ThrowIfNotReady();
            if (CanUndo) Prepare();

            GdlChange<TPosition> change = null;
            try
            {
                Edit(() =>
                {
                    if (!CanUndo) return;
                    change = _history[^1];
                    _history.RemoveAt(_history.Count - 1);
                    _sentences.RemoveRange(_sentences.Count - change.Log.Count, change.Log.Count);
                    try { change.TakeBack(); }
                    finally { change.TakenBack?.Invoke(); }
                });
            }
            finally
            {
                // Everything was put back, even if a listener of an object has failed.
                if (change != null) Notify(change.Added, change.Removed, change.EndCreated);
            }

            return change != null;
        }

        private void Trim()
        {
            var count = Math.Max(_history.Count - _historyLimit, 0);
            var changes = _history.Take(count).ToArray();
            _history.RemoveRange(0, count);
            foreach (var change in changes) change.EndDropped();
        }

        // What cannot come back is disposed at last, when everybody has let go of it.
        private void Notify(IEnumerable<object> removed, IEnumerable<object> added, Action end)
        {
            try
            {
                Follow();
                foreach (var each in removed) Removed?.Invoke(each);
                foreach (var each in added) Added?.Invoke(each);
                Changed?.Invoke();
            }
            finally
            {
                Guard(end);
            }
        }

        // Domains --------------------
        /// <summary>
        /// Comes before each text and each Undo, while the editor can still be used. A domain that shows something that
        /// no sentence has done, such as a point on its way, puts it back here.
        /// </summary>
        protected virtual void Prepare() { }

        /// <summary>
        /// Says why the domain cannot take what the sentences of a text have done, or null. All of the text is taken
        /// back then. It gets everything that was made, changed or dropped, and may not change anything itself. An Undo
        /// does not ask.
        /// </summary>
        protected virtual string FindFault(IReadOnlyCollection<object> touched) => null;

        /// <summary>
        /// Lets the domain follow after each text and each Undo, before anybody else hears of it.
        /// </summary>
        protected virtual void Follow() { }

        // Lifetime --------------------
        private void Edit(Action action)
        {
            ThrowIfNotReady();
            Guard(action);
        }

        private void Guard(Action action)
        {
            IsEditing = true;
            try { action(); }
            finally { IsEditing = false; }
        }

        private void ThrowIfNotReady()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            if (IsEditing) throw new InvalidOperationException("The editor cannot be used again while it is editing.");
        }

        /// <summary>
        /// Ends what was removed. Everything else stays as it is, and nothing can be undone any more.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;

            Edit(() =>
            {
                _historyLimit = 0;
                try { Trim(); }
                finally { IsDisposed = true; }
            });
        }
    }
}
