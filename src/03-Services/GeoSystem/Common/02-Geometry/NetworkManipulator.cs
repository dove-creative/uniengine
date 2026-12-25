using System;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.Geometry
{
    public enum ManipulatorState { Idle, Holding, Dragging }

    /// <summary>
    /// What has come of a gesture. None means that there was no gesture.
    /// </summary>
    public enum ManipulatorResult { None, Clicked, Dragged, Canceled }

    /// <summary>
    /// A hand that works on a network. It takes hold of something, and then either clicks it or drags it. The states
    /// and the ways between them are the same for every manipulator, and each gesture ends as a click, as a drag or
    /// canceled. Whoever derives from it decides what can be held, and what a click and a drag do.
    /// </summary>
    public abstract class NetworkManipulator<TPosition> : IDisposable
    {
        // Front --------------------
        public ManipulatorState State { get; private set; }
        /// <summary>
        /// What the hand holds. Null when it is idle, and when it has taken hold of a free place.
        /// </summary>
        public object Held { get; private set; }
        /// <summary>
        /// What was detected when the gesture began.
        /// </summary>
        public Detection<TPosition> Detection { get; private set; }
        /// <summary>
        /// Where the pointer was when the gesture began.
        /// </summary>
        public TPosition Start { get; private set; }
        /// <summary>
        /// Where the pointer is now.
        /// </summary>
        public TPosition Position { get; private set; }

        // Property
        public bool IsDisposed { get; private set; }

        // Control
        /// <summary>
        /// How far the pointer can go before a click becomes a drag, because a click moves the hand a little, too. It
        /// is a distance in the network, so it depends on how large the network is shown.
        /// </summary>
        public float DragDistance
        {
            get => _dragDistance;
            set => _dragDistance = value >= 0f ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        // Internal
        private float _dragDistance;
        private bool _isEditing;


        // Content --------------------
        // Gestures
        /// <summary>
        /// Begins a gesture. Returns false when nothing can be held there, or when another gesture goes on, such as the
        /// one of another button.
        /// </summary>
        /// <param name="position">Where the pointer is, without any snapping.</param>
        /// <param name="detection">What is there.</param>
        public bool Press(TPosition position, Detection<TPosition> detection)
        {
            EnterEdit();
            try
            {
                if (State != ManipulatorState.Idle || !TryHold(detection, out var held)) return false;
                (State, Held, Detection) = (ManipulatorState.Holding, held, detection);
                (Start, Position) = (position, position);

                return true;
            }
            finally { _isEditing = false; }
        }

        /// <summary>
        /// Follows the pointer. Once a drag has begun it stays one, even when the pointer comes back.
        /// </summary>
        public void Move(TPosition position)
        {
            EnterEdit();
            try
            {
                if (State == ManipulatorState.Idle) return;
                if (IsLost())
                {
                    End(isReleased: false);
                    return;
                }

                Position = position;
                if (State == ManipulatorState.Holding && Measure(Start, position) <= DragDistance) return;
                Follow();
            }
            finally { _isEditing = false; }
        }

        private void Follow()
        {
            var isGoingOn = false;
            try
            {
                if (State == ManipulatorState.Holding)
                {
                    State = ManipulatorState.Dragging;
                    BeginDrag();
                }

                Drag();
                isGoingOn = true;
            }
            finally
            {
                if (!isGoingOn) End(isReleased: false);
            }
        }

        /// <summary>
        /// Ends the gesture where the pointer was last. It is canceled when what was held is gone, or when nothing can
        /// come of the drag.
        /// </summary>
        public ManipulatorResult Release()
        {
            EnterEdit();
            try
            {
                return State == ManipulatorState.Idle ? ManipulatorResult.None : End(isReleased: !IsLost());
            }
            finally { _isEditing = false; }
        }

        /// <summary>
        /// Ends the gesture without a result. Returns false when there is none.
        /// </summary>
        public bool Cancel()
        {
            EnterEdit();
            try
            {
                if (State == ManipulatorState.Idle) return false;
                End(isReleased: false);

                return true;
            }
            finally { _isEditing = false; }
        }

        // Every gesture ends here, whatever the rules throw.
        private ManipulatorResult End(bool isReleased)
        {
            var isDragging = State == ManipulatorState.Dragging;
            var isDone = false;
            try
            {
                if (isReleased && !isDragging)
                {
                    Click();
                    return ManipulatorResult.Clicked;
                }

                isDone = isReleased && EndDrag();
                return isDone ? ManipulatorResult.Dragged : ManipulatorResult.Canceled;
            }
            finally
            {
                try
                {
                    if (isDragging && !isDone) TakeBack();
                }
                finally
                {
                    (State, Held, Detection) = (ManipulatorState.Idle, null, default);
                    (Start, Position) = (default, default);
                }
            }
        }

        private bool IsLost() => Held != null && (Held is ILifecycleSubject { IsDisposed: true } || IsGone(Held));

        // Rules --------------------
        /// <summary>
        /// Decides what the hand takes hold of. Null stands for a free place, which can be held as well.
        /// </summary>
        protected abstract bool TryHold(Detection<TPosition> detection, out object held);

        /// <summary>
        /// Finds the distance that is compared with DragDistance.
        /// </summary>
        protected abstract float Measure(TPosition from, TPosition to);

        /// <summary>
        /// Whether something is not there any more, although it was not disposed. The gesture is canceled then.
        /// </summary>
        protected virtual bool IsGone(object thing) => false;

        protected abstract void Click();

        /// <summary>
        /// Comes once in front of the first Drag. Either EndDrag returns true later or TakeBack comes.
        /// </summary>
        protected virtual void BeginDrag() { }

        /// <summary>
        /// Comes each time that the pointer has moved. It can already change the network, or only find out what would
        /// change.
        /// </summary>
        protected virtual void Drag() { }

        /// <summary>
        /// Returns false when nothing can come of the drag, so that it is canceled.
        /// </summary>
        protected abstract bool EndDrag();

        /// <summary>
        /// Puts everything back to where it was before the drag. What was held can be gone by then.
        /// </summary>
        protected virtual void TakeBack() { }

        // Lifetime --------------------
        private void EnterEdit()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            if (_isEditing) throw new InvalidOperationException("A gesture cannot be changed from its own calls.");
            _isEditing = true;
        }

        /// <summary>
        /// Cancels the gesture that goes on. The network stays as it is.
        /// </summary>
        public virtual void Dispose()
        {
            if (IsDisposed) return;

            try { Cancel(); }
            finally { IsDisposed = !_isEditing; }
        }
    }
}
