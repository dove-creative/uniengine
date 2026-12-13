using System;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ISnapHandle<P> : IColliderHandle<P>
    {
        P GetDesiredPoint(P referencePoint);
    }

    public class SnapHandle<P> : ColliderHandle<P>, ISnapHandle<P>
    {
        private Func<P, P> _getDesiredPoint;


        public SnapHandle(
            CollisionSpace<P> space,
            IColliderObject<P> colliderObject,
            object subject,
            Func<P, P> getDesiredPoint,
            ColliderCallbacks<P> callbacks = null,
            uint layers = 1U,
            uint masks = uint.MaxValue)
            : base(space, colliderObject, Validate(subject, getDesiredPoint), callbacks, layers, masks) =>
            _getDesiredPoint = getDesiredPoint;

        private static object Validate(object subject, Func<P, P> getDesiredPoint)
        {
            SpatialValidation.Required(getDesiredPoint, nameof(getDesiredPoint));
            return subject;
        }

        public P GetDesiredPoint(P referencePoint)
        {
            ThrowIfInvalid();
            SpatialVector<P>.Validate(referencePoint, nameof(referencePoint));
            var desiredPoint = ReadBinding(() =>
            {
                var point = _getDesiredPoint(referencePoint);
                SpatialVector<P>.Validate(point, nameof(point));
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
