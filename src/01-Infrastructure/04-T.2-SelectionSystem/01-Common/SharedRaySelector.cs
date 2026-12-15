using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    public sealed class SharedRaySelector<TPosition> : RaySelector<TPosition>
    {
        public SpatialQuery<TPosition> Query { get; }
        public override SpatialRaycastHit<TPosition>? Hit =>
            ReferenceEquals(_selectedHits, Query.Hits) && base.Hit is { } hit && Allows(hit.Collider) ? hit : null;
        protected override object QueryIdentity => (base.QueryIdentity, Query.QueryIdentity);
        private IReadOnlyList<SpatialRaycastHit<TPosition>> _selectedHits;


        public SharedRaySelector(SpatialQuery<TPosition> query) =>
            Query = query ?? throw new ArgumentNullException(nameof(query));

        protected override IEnumerable<ColliderHandle> FindCandidates() => CollectOrdered(FindHits());

        protected override IEnumerable<SpatialRaycastHit<TPosition>> FindHits()
        {
            _selectedHits = Query.Hits;
            foreach (var hit in _selectedHits)
                if (Allows(hit.Collider)) yield return hit;
        }
    }
}
