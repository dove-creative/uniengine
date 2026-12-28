using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.Gdl
{
    /// <summary>
    /// Selects the points and lines of an editor, and moves or drops them. Nothing moves before a drag has ended, which
    /// is a single sentence then and can be undone like one that was written.
    /// </summary>
    public class GdlManipulator<TPosition> : NetworkManipulator<TPosition>
    {
        // Front --------------------
        /// <summary>
        /// The points and lines that were clicked or dragged last. The editor only knows them when its Selection asks
        /// here.
        /// </summary>
        public IReadOnlyCollection<object> Selected => _selected;
        /// <summary>
        /// What would move if the drag ended now. Empty when there is no drag, or one that began at a free place.
        /// </summary>
        public IReadOnlyCollection<object> Dragged => _dragged;
        /// <summary>
        /// Where the drag has taken hold: the place of the point or handle, or the one on the line.
        /// </summary>
        public TPosition Origin { get; private set; }
        /// <summary>
        /// Where the Origin would be if the drag ended now. A derived class can hold back what cannot go there,
        /// together with the Way.
        /// </summary>
        public TPosition Target { get; protected set; }
        /// <summary>
        /// Why the last drag, or the last DropSelected, could not be done. Null when nothing was wrong.
        /// </summary>
        public string Refusal { get; private set; }

        // Property
        public event Action SelectionChanged;

        // Control
        /// <summary>
        /// Whether a click adds to what is selected, or takes away from it, and a drag takes along what is selected.
        /// </summary>
        public bool IsAdding { get; set; }
        /// <summary>
        /// Finds the place where something belongs that was dragged to another one, such as the next one on a grid. A
        /// single point or handle goes exactly there. Several things and lines keep their places to each other.
        /// </summary>
        public Func<TPosition, TPosition> Snap { get; set; }

        // Internal
        /// <summary>
        /// How far everything goes. A single point or handle goes to the Target instead.
        /// </summary>
        protected TPosition Way { get; set; }
        private readonly GdlEditor<TPosition> _editor;
        // They are in the order in which they were selected.
        private readonly List<object> _selected = new();
        private readonly List<object> _dragged = new();

        // Lines and several things only move together, and not to a place.
        private bool IsSingle => _dragged.Count == 1 && _dragged[0] is IPositioned<TPosition>;


        // Content --------------------
        // Construction
        public GdlManipulator(GdlEditor<TPosition> editor)
        {
            _editor = editor ?? throw new ArgumentNullException(nameof(editor));
            _editor.Removed += Forget;
        }

        // Selection --------------------
        /// <summary>
        /// Selects these points and lines and nothing else.
        /// </summary>
        public void Select(params object[] things)
        {
            ThrowIfDisposed();
            if (things == null) throw new ArgumentNullException(nameof(things));
            if (!things.All(IsSelectable))
                throw new ArgumentException("Only points and lines that are there can be selected.", nameof(things));

            if (TrySelect(things)) SelectionChanged?.Invoke();
        }

        private bool IsSelectable(object thing) =>
            thing is INode<TPosition> or IReadOnlySegment<TPosition> && !_editor.IsGone(thing);

        /// <summary>
        /// Drops what is selected, together with what cannot be there without it, or only the things themselves.
        /// Returns false when nothing is selected or when it cannot be done.
        /// </summary>
        public bool DropSelected(bool isSingle = false)
        {
            ThrowIfDisposed();
            Refusal = null;
            var things = FindSelected();

            return things.Length > 0 && TryRun(new DropSentence<TPosition>(default, CreateTerms(things), isSingle));
        }

        // Someone else can have disposed a part of it.
        private object[] FindSelected() => _selected.Where(thing => !_editor.IsGone(thing)).ToArray();

        private bool TrySelect(IEnumerable<object> things)
        {
            var selected = things.Distinct().ToArray();
            if (selected.SequenceEqual(_selected)) return false;
            _selected.Clear();
            _selected.AddRange(selected);

            return true;
        }

        private void Forget(object thing)
        {
            if (_selected.Remove(thing)) SelectionChanged?.Invoke();
        }

        // Gestures --------------------
        protected override bool TryHold(Detection<TPosition> detection, out object held)
        {
            held = (object)detection.Node ?? (object)detection.Handle ?? detection.Segment;
            Refusal = null;

            return held is ControlHandle<TPosition> ? !IsHandleGone(detection) : !_editor.IsGone(held);
        }

        protected override bool IsGone(object thing) =>
            thing is ControlHandle<TPosition> ? IsHandleGone(Detection) : _editor.IsGone(thing);

        private bool IsHandleGone(Detection<TPosition> detection) =>
            _editor.IsGone(detection.Segment) || FindHandle(detection) < 0;

        // A line that gets another shape has other handles.
        private static int FindHandle(Detection<TPosition> detection) =>
            detection.Segment is IShapedSegment<TPosition> { ShaperEntry: { } entry }
                ? entry.Handles.IndexOf(detection.Handle)
                : -1;

        protected override float Measure(TPosition from, TPosition to) =>
            MathF.Sqrt(_editor.Space.GetNumbers(Subtract(to, from)).Sum(number => number * number));

        // A handle is a part of its line and is not selected by itself.
        protected override void Click()
        {
            if (Held is ControlHandle<TPosition>) return;

            var things = Held == null ? Array.Empty<object>() : new[] { Held };
            if (IsAdding)
            {
                var selected = FindSelected();
                things = (selected.Contains(Held) ? selected.Except(things) : selected.Concat(things)).ToArray();
            }

            if (TrySelect(things)) SelectionChanged?.Invoke();
        }

        protected override void BeginDrag()
        {
            Origin = Held is IPositioned<TPosition> positioned ? positioned.Position : Detection.Position;
            (Target, Way) = (Origin, default);
            if (Held == null) return;

            var selected = FindSelected();
            var isTogether = IsAdding || selected.Contains(Held);
            if (isTogether && Held is not ControlHandle<TPosition>) _dragged.AddRange(selected);
            if (!_dragged.Contains(Held)) _dragged.Add(Held);
        }

        protected override void Drag()
        {
            var way = Subtract(Position, Start);
            var place = _editor.Space.Add(Origin, way);
            if (Snap == null) (Way, Target) = (way, place);
            else if (IsSingle)
            {
                Target = Snap(place);
                Way = Subtract(Target, Origin);
            }
            else
            {
                Way = Subtract(Snap(place), Snap(Origin));
                Target = _editor.Space.Add(Origin, Way);
            }
        }

        /// <summary>
        /// Finds the points and handles that go along with what is dragged, such as the ends of a line. Null when they
        /// cannot move, which the sentence says in the end.
        /// </summary>
        protected IReadOnlyList<object> FindMoving()
        {
            var things = _dragged.Where(thing => !IsGone(thing)).ToArray();
            var moving = MoveSentence<TPosition>.FindMoving(things, out _);
            return moving?.Any(each => each is IGeoLockable { IsLocked: true }) == false ? moving : null;
        }

        protected override bool EndDrag()
        {
            // The rest can still move when something has gone during the drag.
            var things = _dragged.Where(thing => !IsGone(thing)).ToArray();
            if (things.Length == 0 || EqualityComparer<TPosition>.Default.Equals(Origin, Target)) return false;

            var terms = CreateTerms(things);
            var sentence = new MoveSentence<TPosition>(default, terms, !IsSingle, IsSingle ? Target : Way);
            var isDone = TryRun(sentence, Held is ControlHandle<TPosition> ? null : things);
            if (isDone) ClearDrag();
            return isDone;
        }

        protected override void TakeBack() => ClearDrag();

        private void ClearDrag()
        {
            _dragged.Clear();
            (Origin, Target, Way) = (default, default, default);
        }

        // Sentences --------------------
        private IReadOnlyList<GdlTerm> CreateTerms(IEnumerable<object> things) => things.Select(thing =>
        {
            if (thing is not ControlHandle<TPosition>) return new GdlTerm(() => thing);

            var line = Detection.Segment;
            return new GdlTerm(() => line, GdlTerm.Handles, FindHandle(Detection));
        }).ToArray();

        // The things are selected before anybody hears of the change.
        private bool TryRun(GdlSentence<TPosition> sentence, IReadOnlyCollection<object> selected = null)
        {
            var isDone = false;
            var isSelected = false;
            try
            {
                _editor.Run(new[] { sentence }, () =>
                {
                    isDone = true;
                    isSelected = selected != null && TrySelect(selected);
                }, null);
            }
            catch (GdlException error) when (!isDone)
            {
                Refusal = error.Message;
            }
            finally
            {
                if (isSelected) SelectionChanged?.Invoke();
            }

            return isDone;
        }

        private TPosition Subtract(TPosition one, TPosition other)
        {
            var space = _editor.Space;
            var numbers = space.GetNumbers(one).Zip(space.GetNumbers(other), (left, right) => left - right);

            return space.CreatePosition(numbers.ToArray());
        }

        // Lifetime --------------------
        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
        }

        public override void Dispose()
        {
            if (IsDisposed) return;

            try
            {
                base.Dispose();
            }
            finally
            {
                if (IsDisposed) _editor.Removed -= Forget;
            }
        }
    }
}
