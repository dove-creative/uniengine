using System;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public sealed class ColliderCallbacks<TPosition>
    {
        public Action<CollisionInfo<TPosition>> CollisionEnter { get; }
        public Action<CollisionInfo<TPosition>> CollisionStay { get; }
        public Action<CollisionInfo<TPosition>> CollisionExit { get; }
        public Action<CollisionInfo<TPosition>> TriggerEnter { get; }
        public Action<CollisionInfo<TPosition>> TriggerStay { get; }
        public Action<CollisionInfo<TPosition>> TriggerExit { get; }
        public Action Disposed { get; }
        public Action Disconnected { get; }


        public ColliderCallbacks(
            Action<CollisionInfo<TPosition>> collisionEnter = null,
            Action<CollisionInfo<TPosition>> collisionStay = null,
            Action<CollisionInfo<TPosition>> collisionExit = null,
            Action<CollisionInfo<TPosition>> triggerEnter = null,
            Action<CollisionInfo<TPosition>> triggerStay = null,
            Action<CollisionInfo<TPosition>> triggerExit = null,
            Action disposed = null,
            Action disconnected = null)
        {
            CollisionEnter = collisionEnter;
            CollisionStay = collisionStay;
            CollisionExit = collisionExit;
            TriggerEnter = triggerEnter;
            TriggerStay = triggerStay;
            TriggerExit = triggerExit;
            Disposed = disposed;
            Disconnected = disconnected;
        }

        internal Action<CollisionInfo<TPosition>> Select(bool trigger, CollisionPhase phase) => trigger
            ? (phase == CollisionPhase.Enter ? TriggerEnter : phase == CollisionPhase.Exit ? TriggerExit : TriggerStay)
            : (phase == CollisionPhase.Enter ? CollisionEnter
                : phase == CollisionPhase.Exit ? CollisionExit : CollisionStay);
    }
}
