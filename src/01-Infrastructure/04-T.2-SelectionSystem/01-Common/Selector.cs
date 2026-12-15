using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    public abstract class Selector : ISelector
    {
        public uint Layers { get; set; } = 1U;
        public uint Masks { get; set; } = uint.MaxValue;


        public abstract IReadOnlyList<ColliderHandle> Select();

        protected bool Allows(ColliderHandle<Vector2> handle) => Allows<Vector2>(handle);
        protected bool Allows(ColliderHandle<Vector3> handle) => Allows<Vector3>(handle);

        protected bool Allows<TPosition>(ColliderHandle<TPosition> handle) =>
            handle != null && handle.IsConnected && handle.Enabled
            && SpatialFilter.Allows(Layers, Masks, handle.AppliedLayers, handle.AppliedMasks);

        protected IReadOnlyList<ColliderHandle> Distinct(IEnumerable<ColliderHandle> candidates)
        {
            if (candidates == null)
                throw new InvalidOperationException("The selector returned no candidate collection.");
            var seen = new HashSet<ColliderHandle>(ColliderHandleComparer.Instance);
            var result = new List<ColliderHandle>();
            foreach (var handle in candidates)
                if (handle != null && !handle.IsBoundary && handle.IsValid && seen.Add(handle)) result.Add(handle);
            return result.AsReadOnly();
        }

        protected static Vector2 ValidatePoint(Vector2 value, string name)
        {
            if (float.IsNaN(value.X) || float.IsInfinity(value.X) ||
                float.IsNaN(value.Y) || float.IsInfinity(value.Y)) throw new ArgumentOutOfRangeException(name);
            return value;
        }
    }

    public abstract class RaySelector : Selector, IRaySelector
    {
        protected virtual object QueryIdentity => (Layers, Masks);
        private object _previousQuery;
        private ColliderHandle _previous;


        public override IReadOnlyList<ColliderHandle> Select() => SelectCandidate(false);
        public IReadOnlyList<ColliderHandle> SelectNext() => SelectCandidate(true);
        protected abstract IEnumerable<ColliderHandle> FindCandidates();
        protected virtual void OnSelected(ColliderHandle handle) { }

        private IReadOnlyList<ColliderHandle> SelectCandidate(bool next)
        {
            OnSelected(null);
            var identity = QueryIdentity;
            var candidates = Distinct(FindCandidates());
            var index = 0;
            if (next && Equals(identity, _previousQuery))
                for (var i = 0; i < candidates.Count; i++)
                    if (ReferenceEquals(candidates[i], _previous)) { index = (i + 1) % candidates.Count; break; }
            _previousQuery = identity;
            _previous = candidates.Count == 0 ? null : candidates[index];
            OnSelected(_previous);
            return _previous == null ? Array.Empty<ColliderHandle>() : Array.AsReadOnly(new[] { _previous });
        }
    }

    public abstract class RaySelector<TPosition> : RaySelector, IRaySelector<TPosition>
    {
        public virtual SpatialRaycastHit<TPosition>? Hit { get; private set; }
        private readonly Dictionary<ColliderHandle, SpatialRaycastHit<TPosition>> _hits =
            new(ColliderHandleComparer.Instance);


        protected abstract IEnumerable<SpatialRaycastHit<TPosition>> FindHits();

        protected override IEnumerable<ColliderHandle> FindCandidates()
        {
            var hits = FindHits() ?? throw new InvalidOperationException("The selector returned no hit collection.");
            var ordered = new List<SpatialRaycastHit<TPosition>>(hits);
            ordered.Sort((first, second) => first.Distance.CompareTo(second.Distance));
            return CollectOrdered(ordered);
        }

        protected IEnumerable<ColliderHandle> CollectOrdered(IEnumerable<SpatialRaycastHit<TPosition>> ordered)
        {
            _hits.Clear();
            var candidates = new List<ColliderHandle>();
            foreach (var hit in ordered)
            {
                if (hit.Collider == null || _hits.ContainsKey(hit.Collider)) continue;
                _hits.Add(hit.Collider, hit);
                candidates.Add(hit.Collider);
            }
            return candidates;
        }

        protected override void OnSelected(ColliderHandle handle) =>
            Hit = handle != null && _hits.TryGetValue(handle, out var hit) ? hit : null;
    }

    public abstract class RectangularSelector : Selector, IRectangularSelector
    {
        public Vector2 Start
        {
            get => _start;
            set => _start = ValidatePoint(value, nameof(Start));
        }
        public Vector2 End
        {
            get => _end;
            set => _end = ValidatePoint(value, nameof(End));
        }
        private Vector2 _start;
        private Vector2 _end;


        public override IReadOnlyList<ColliderHandle> Select() => Distinct(FindCandidates());
        protected abstract IEnumerable<ColliderHandle> FindCandidates();
    }
}
