using System;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ISnapHandle<TPosition> : IColliderHandle<TPosition>
    {
        TPosition GetDesiredPoint(TPosition referencePoint);
    }

    public class SnapHandle<TPosition> : ColliderHandle<TPosition>, ISnapHandle<TPosition>
    {
        private Func<TPosition, TPosition> _getDesiredPoint;


        public SnapHandle(
            CollisionSpace<TPosition> space,
            object subject,
            Func<TPosition, TPosition> getDesiredPoint,
            ColliderCallbacks<TPosition> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, Validate(subject, getDesiredPoint), callbacks, layers, masks) =>
            _getDesiredPoint = getDesiredPoint;

        private static object Validate(object subject, Func<TPosition, TPosition> getDesiredPoint)
        {
            SpatialValidation.Required(getDesiredPoint, nameof(getDesiredPoint));
            return subject;
        }

        public TPosition GetDesiredPoint(TPosition referencePoint)
        {
            ThrowIfInvalid();
            SpatialVector<TPosition>.Validate(referencePoint, nameof(referencePoint));
            var desiredPoint = ReadCallback(() =>
            {
                var point = _getDesiredPoint(referencePoint);
                SpatialVector<TPosition>.Validate(point, nameof(point));
                return point;
            });
            ThrowIfInvalid();
            return desiredPoint;
        }

        protected override void OnDispose()
        {
            _getDesiredPoint = null;
            base.OnDispose();
        }
    }
}
