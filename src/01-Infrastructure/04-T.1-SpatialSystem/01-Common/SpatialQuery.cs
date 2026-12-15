using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ISpatialQuery<TPosition> : IDisposable
    {
        bool Enabled { get; set; }
        SpatialQueryFilter Filter { get; set; }
    }

    public interface IRay<TPosition> : ISpatialQuery<TPosition>
    {
        TPosition Origin { get; set; }
        TPosition Direction { get; set; }
        float MaxDistance { get; set; }
        IReadOnlyList<SpatialRaycastHit<TPosition>> Hits { get; }
    }

    public abstract class SpatialQuery<TPosition> : ISpatialQuery<TPosition>
    {
        public RayManager<TPosition> Manager { get; private set; }
        public bool IsDisposed { get; private set; }
        public bool Enabled
        {
            get => _enabled;
            set => Change(ref _enabled, value);
        }
        public SpatialQueryFilter Filter
        {
            get => _filter;
            set => Change(ref _filter, value);
        }

        internal IReadOnlyList<SpatialRaycastHit<TPosition>> Results { get; private set; } =
            Array.Empty<SpatialRaycastHit<TPosition>>();
        internal bool IsOwned => _notifyOwner != null;
        internal virtual object QueryIdentity => _revision;
        private Action<IDisposable> _notifyOwner;
        private bool _enabled = true;
        private SpatialQueryFilter _filter;
        private long _revision;


        internal SpatialQuery(SpatialQueryFilter? filter) => _filter = filter ?? SpatialQueryFilter.Default;

        // Only queries built on this class carry the refresh and lifetime guarantees of RayManager.
        internal static SpatialQuery<TPosition> From(ISpatialQuery<TPosition> query, string name)
        {
            if (query == null) throw new ArgumentNullException(name);
            return query as SpatialQuery<TPosition>
                ?? throw new ArgumentException("Only queries created by the Spatial System are supported.", name);
        }

        // Ownership survives detaching from a space and ends only when the query is disposed.
        internal void RegisterOwned(RayManager<TPosition> manager, Action<IDisposable> notifyOwner)
        {
            if (IsOwned) throw new InvalidOperationException("The query already has an owner.");
            if (notifyOwner == null) throw new ArgumentNullException(nameof(notifyOwner));
            manager.Register(this);
            _notifyOwner = notifyOwner;
        }

        internal void Attach(RayManager<TPosition> manager)
        {
            Manager = manager;
            Invalidate();
        }

        protected void Change<T>(ref T field, T value)
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            Invalidate();
        }

        private void Invalidate()
        {
            _revision++;
            ClearResults();
        }

        internal void ClearResults() => Results = Array.Empty<SpatialRaycastHit<TPosition>>();

        internal void Refresh(RayManager<TPosition> manager)
        {
            var revision = _revision;
            var results = Query(manager.Space);
            if (_revision == revision) Results = results;
        }

        internal abstract IReadOnlyList<SpatialRaycastHit<TPosition>> Query(CollisionSpace<TPosition> space);
        internal virtual void OnDispose() { }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            Manager?.Unregister(this);
            OnDispose();
            var notifyOwner = _notifyOwner;
            _notifyOwner = null;
            notifyOwner?.Invoke(this);
        }
    }

    public sealed class Ray<TPosition> : SpatialQuery<TPosition>, IRay<TPosition>
    {
        public TPosition Origin
        {
            get => _origin;
            set
            {
                SpatialVector<TPosition>.Validate(value, nameof(Origin));
                Change(ref _origin, value);
            }
        }
        public TPosition Direction
        {
            get => _direction;
            set
            {
                SpatialVector<TPosition>.Validate(value, nameof(Direction));
                SpatialVector<TPosition>.Direction(value, nameof(Direction));
                Change(ref _direction, value);
            }
        }
        public float MaxDistance
        {
            get => _maxDistance;
            set
            {
                SpatialValidation.Distance(value, nameof(MaxDistance));
                Change(ref _maxDistance, value);
            }
        }
        public IReadOnlyList<SpatialRaycastHit<TPosition>> Hits => Results;
        private TPosition _origin;
        private TPosition _direction;
        private float _maxDistance;


        public Ray(TPosition origin, TPosition direction, float maxDistance = float.PositiveInfinity,
            SpatialQueryFilter? filter = null) : base(filter)
        {
            Origin = origin;
            Direction = direction;
            MaxDistance = maxDistance;
        }

        internal override IReadOnlyList<SpatialRaycastHit<TPosition>> Query(CollisionSpace<TPosition> space) =>
            space.RaycastAll(Origin, Direction, MaxDistance, Filter);
    }
}
