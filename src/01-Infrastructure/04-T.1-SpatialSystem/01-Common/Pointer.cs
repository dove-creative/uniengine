using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public readonly struct ScreenRayProjection
    {
        public Vector3 Origin { get; }
        public Vector3 Direction { get; }
        public float MaxDistance { get; }
        public object ViewIdentity { get; }


        public ScreenRayProjection(Vector3 origin, Vector3 direction,
            float maxDistance = float.PositiveInfinity, object viewIdentity = null)
        {
            SpatialValidation.Vector(origin, nameof(origin));
            SpatialValidation.Vector(direction, nameof(direction));
            SpatialValidation.Distance(maxDistance, nameof(maxDistance));
            Origin = origin;
            Direction = SpatialValidation.Direction(direction, nameof(direction));
            MaxDistance = maxDistance;
            ViewIdentity = viewIdentity;
        }
    }

    public interface IScreenRayAgency<TPosition>
    {
        IReadOnlyList<AgencyRaycastHit<TPosition>> RaycastScreen(
            ScreenRayProjection projection, SpatialQueryFilter filter);
    }

    public interface IScreenInput
    {
        Vector2 ScreenPosition { get; set; }
    }

    public interface IPointer<TPosition> : ISpatialQuery<TPosition>, IScreenInput
    {
        IReadOnlyList<SpatialRaycastHit<TPosition>> Hits { get; }
    }

    public class Pointer<TPosition> : SpatialQuery<TPosition>, IPointer<TPosition>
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
        public IReadOnlyList<SpatialRaycastHit<TPosition>> Hits => Results;
        internal override object QueryIdentity => (base.QueryIdentity, _projection);
        private Vector2 _screenPosition;
        private ScreenRayProjection? _projection;
        private Func<Vector2, ScreenRayProjection?> _project;


        public Pointer(Func<Vector2, ScreenRayProjection?> project, SpatialQueryFilter? filter = null)
            : base(filter) => _project = project ?? throw new ArgumentNullException(nameof(project));

        internal override IReadOnlyList<SpatialRaycastHit<TPosition>> Query(CollisionSpace<TPosition> space)
        {
            _projection = _project(ScreenPosition);
            if (!_projection.HasValue || Manager?.Space != space || !Enabled)
                return Array.Empty<SpatialRaycastHit<TPosition>>();
            return space.RaycastScreen(_projection.Value, Filter);
        }

        internal override void OnDispose()
        {
            _project = null;
            _projection = null;
        }
    }
}
