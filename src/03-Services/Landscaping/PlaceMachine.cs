using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Landscaping
{
    public enum PlaceState { Created, Editing, Placed, Cancelled }

    public abstract class PlaceMachine<P> : IDisposable
    {
        // Front
        public PlaceState State { get; private set; }
        public bool CanPlace => State == PlaceState.Editing && !_disposed && CanCommit;
        public IReadOnlyList<IProp> PreviewProps { get; }
        public int Seed { get; }
        public bool RandomFlip { get; }

        // Internal
        protected ILandscapeGeometry<P> Geometry => _landscaper.Geometry;
        protected abstract bool CanCommit { get; }
        private readonly Landscaper<P> _landscaper;
        private readonly List<IProp> _props = new();
        private readonly List<IProp> _slots = new();
        private bool _disposed;
        private bool _updating;


        // Content --------------------
        // Lifecycle
        protected PlaceMachine(Landscaper<P> landscaper, int seed, bool randomFlip)
        {
            _landscaper = landscaper;
            Seed = seed;
            RandomFlip = randomFlip;
            PreviewProps = _props.AsReadOnly();
        }

        public void Start(P point)
        {
            RequireState(PlaceState.Created);
            Geometry.Validate(point);
            State = PlaceState.Editing;
            OnStart(point);
            Refresh();
        }

        // Starts without a preview, for a task whose whole input is already known.
        protected void StartWithoutPreview()
        {
            RequireState(PlaceState.Created);
            State = PlaceState.Editing;
        }

        public bool Place()
        {
            RequireEditing();
            if (!CanCommit) return false;
            Refresh(true);
            _updating = true;
            try
            {
                _landscaper.PropPlacer.Place(Array.AsReadOnly(_props.ToArray()));
                State = PlaceState.Placed;
                _props.Clear();
                _slots.Clear();
                return true;
            }
            catch
            {
                State = PlaceState.Cancelled;
                Release();
                throw;
            }
            finally { _updating = false; }
        }

        public void Cancel()
        {
            if (_updating) throw new InvalidOperationException("A placement callback cannot change the current task.");
            if (State == PlaceState.Placed || State == PlaceState.Cancelled) return;
            State = PlaceState.Cancelled;
            Release();
        }

        public void Dispose()
        {
            if (_disposed) return;
            Cancel();
            _disposed = true;
        }

        // Preview
        protected abstract void OnStart(P point);
        protected abstract IReadOnlyList<P> GetPositions(bool committing);

        // Leaves a prop in the slot of every point that gets one.
        protected virtual void FillSlots(IReadOnlyList<P> points)
        {
            for (var index = 0; index < points.Count; index++)
            {
                if (GetProp(index) == null) CreateProp(index);
                MoveProp(index, points[index]);
            }
        }

        protected void Refresh(bool committing = false)
        {
            _updating = true;
            try
            {
                var points = GetPositions(committing);
                foreach (var point in points) Geometry.Validate(point);

                while (_slots.Count > points.Count)
                {
                    var index = _slots.Count - 1;
                    var prop = _slots[index];
                    _slots.RemoveAt(index);
                    prop?.Dispose();
                }

                while (_slots.Count < points.Count) _slots.Add(null);
                FillSlots(points);

                _props.Clear();
                foreach (var prop in _slots)
                    if (prop != null) _props.Add(prop);
            }
            catch
            {
                State = PlaceState.Cancelled;
                Release();
                throw;
            }
            finally { _updating = false; }
        }

        // Slots
        protected IProp GetProp(int index) => _slots[index];

        // A slot always gets the same random values, so a prop made again looks like the one before it.
        protected void CreateProp(int index)
        {
            var random = SlotRandom(index, 1);
            var factory = _landscaper.PropFactories[random.Next(_landscaper.PropFactories.Count)];
            _slots[index] = factory.Create(random)
                ?? throw new InvalidOperationException("The factory returned no prop.");
        }

        protected void MoveProp(int index, P point) =>
            _landscaper.PropPlacer.Move(_slots[index], GetPlacement(index, point));

        protected virtual PropPlacement<P> GetPlacement(int index, P point) =>
            new(point, false, default, 0, IsFlipped(index));

        protected bool IsFlipped(int index) => RandomFlip && SlotRandom(index, 6).NextDouble() < 0.5;

        protected void ReleaseProp(int index)
        {
            var prop = _slots[index];
            _slots[index] = null;
            prop?.Dispose();
        }

        // Each use has its own stream, so adding one does not change the results of the others.
        protected Random SlotRandom(int index, int stream)
        {
            unchecked
            {
                var value = (uint)Seed ^ ((uint)index * 0x9E3779B9U) ^ ((uint)stream * 0x85EBCA6BU);
                value = (value ^ (value >> 16)) * 0x7FEB352DU;
                value = (value ^ (value >> 15)) * 0x846CA68BU;
                return new Random((int)(value ^ (value >> 16)));
            }
        }

        // State
        protected void RequireEditing() => RequireState(PlaceState.Editing);

        private void RequireState(PlaceState expected)
        {
            if (_disposed) throw new ObjectDisposedException(GetType().Name);
            if (_updating || State != expected) throw new InvalidOperationException("The task is not in this state.");
        }

        private void Release()
        {
            var props = _slots.ToArray();
            _props.Clear();
            _slots.Clear();
            List<Exception> failures = null;
            foreach (var prop in props)
            {
                try { prop?.Dispose(); }
                catch (Exception exception) { (failures ??= new List<Exception>()).Add(exception); }
            }

            if (failures != null) throw new AggregateException(failures);
        }
    }
}
