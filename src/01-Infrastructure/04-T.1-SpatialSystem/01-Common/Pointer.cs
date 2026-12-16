using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // Finds the colliders that contain a point of the space.
    public class Pointer<TPosition> : SpatialQuery<TPosition>
    {
        public TPosition Position
        {
            get => _position;
            set
            {
                SpatialVector<TPosition>.Validate(value, nameof(Position));
                Change(ref _position, value);
            }
        }
        private TPosition _position;


        public Pointer(QueryManager<TPosition> manager, string name, TPosition position = default,
            SpatialQueryFilter? filter = null) : base(manager, filter)
        {
            Position = position;
            manager.Add(name, this);
        }

        // Nothing is hit on a surface, so a hit has no normal and no distance.
        internal override IReadOnlyList<SpatialRaycastHit<TPosition>> Query(CollisionSpace<TPosition> space)
        {
            var position = Position;
            var colliders = space.OverlapPoint(position, Filter);
            var hits = new List<SpatialRaycastHit<TPosition>>(colliders.Count);
            foreach (var collider in colliders)
                hits.Add(new SpatialRaycastHit<TPosition>(collider, position, default, 0f));

            return hits.AsReadOnly();
        }
    }
}
