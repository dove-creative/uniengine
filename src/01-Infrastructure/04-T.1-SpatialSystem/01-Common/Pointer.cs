using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IScreenInput
    {
        Vector2 ScreenPosition { get; set; }
    }

    public class Pointer<TPosition> : SpatialQuery<TPosition>, IScreenInput
    {
        public Vector2 ScreenPosition
        {
            get => _screenPosition;
            set
            {
                SpatialValidation.Vector(value, nameof(ScreenPosition));
                Change(ref _screenPosition, value);
            }
        }
        internal override object QueryIdentity => (base.QueryIdentity, _projection);
        private Vector2 _screenPosition;
        private ScreenProjection<TPosition>? _projection;
        private Func<Vector2, ScreenProjection<TPosition>?> _project;


        public Pointer(QueryManager<TPosition> manager, string name,
            Func<Vector2, ScreenProjection<TPosition>?> project, SpatialQueryFilter? filter = null)
            : base(manager, filter)
        {
            _project = SpatialValidation.Required(project, nameof(project));
            manager.Add(name, this);
        }

        internal override IReadOnlyList<SpatialRaycastHit<TPosition>> Query(CollisionSpace<TPosition> space)
        {
            var projection = _project(ScreenPosition);

            // The projection callback may have disposed or disabled this query.
            if (IsDisposed || !Enabled) return Array.Empty<SpatialRaycastHit<TPosition>>();

            _projection = projection;
            return projection.HasValue
                ? space.QueryScreen(projection.Value, Filter) : Array.Empty<SpatialRaycastHit<TPosition>>();
        }

        internal override void OnDispose()
        {
            _project = null;
            _projection = null;
        }
    }
}
