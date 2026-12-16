using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // Belongs to the manager it was created with until either of them is disposed.
    public abstract class SpatialQuery<TPosition> : IDisposable
    {
        public QueryManager<TPosition> Manager { get; }
        public IReadOnlyList<SpatialRaycastHit<TPosition>> Hits { get; private set; } =
            Array.Empty<SpatialRaycastHit<TPosition>>();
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

        // Tells a selector whether the conditions are still the ones it selected with.
        internal long Revision => _revision;
        private bool _enabled = true;
        private SpatialQueryFilter _filter;
        private long _revision;


        // A derived constructor adds the query to the manager under a name once its own values are valid.
        internal SpatialQuery(QueryManager<TPosition> manager, SpatialQueryFilter? filter)
        {
            Manager = SpatialValidation.Required(manager, nameof(manager));
            _filter = filter ?? SpatialQueryFilter.Default;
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
            ClearHits();
        }

        internal void ClearHits() => Hits = Array.Empty<SpatialRaycastHit<TPosition>>();

        internal void Refresh()
        {
            var revision = _revision;
            var hits = Query(Manager.Space);
            if (_revision == revision) Hits = hits;
        }

        internal abstract IReadOnlyList<SpatialRaycastHit<TPosition>> Query(CollisionSpace<TPosition> space);

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            Manager.Remove(this);
            Invalidate();
        }
    }

    public sealed class Ray<TPosition> : SpatialQuery<TPosition>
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
        private TPosition _origin;
        private TPosition _direction;
        private float _maxDistance;


        public Ray(QueryManager<TPosition> manager, string name, TPosition origin, TPosition direction,
            float maxDistance = float.PositiveInfinity, SpatialQueryFilter? filter = null) : base(manager, filter)
        {
            Origin = origin;
            Direction = direction;
            MaxDistance = maxDistance;
            manager.Add(name, this);
        }

        internal override IReadOnlyList<SpatialRaycastHit<TPosition>> Query(CollisionSpace<TPosition> space) =>
            space.RaycastAll(Origin, Direction, MaxDistance, Filter);
    }
}
