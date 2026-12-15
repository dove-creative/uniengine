using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    public sealed class SharedRaySelector<TPosition> : RaySelector<TPosition>
    {
        public ISpatialQuery<TPosition> Query => _query;
        public override SpatialRaycastHit<TPosition>? Hit =>
            ReferenceEquals(_selectedHits, _query.Results) && base.Hit is { } hit && Allows(hit.Collider) ? hit : null;
        protected override object QueryIdentity => (base.QueryIdentity, _query.QueryIdentity);
        private readonly SpatialQuery<TPosition> _query;
        private IReadOnlyList<SpatialRaycastHit<TPosition>> _selectedHits;


        public SharedRaySelector(IRay<TPosition> ray) => _query = SpatialQuery<TPosition>.From(ray, nameof(ray));
        public SharedRaySelector(IPointer<TPosition> pointer) =>
            _query = SpatialQuery<TPosition>.From(pointer, nameof(pointer));

        protected override IEnumerable<ColliderHandle> FindCandidates() => CollectOrdered(FindHits());

        protected override IEnumerable<SpatialRaycastHit<TPosition>> FindHits()
        {
            _selectedHits = _query.Results;
            foreach (var hit in _selectedHits)
                if (Allows(hit.Collider)) yield return hit;
        }
    }
}
