using System.Numerics;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Tests
{
    // Each recorder is supplied through one immutable constructor callback bundle.
    // Mutable listeners belong to the test sink, never to the production handle.
    internal sealed class SpatialTestEvents2D
    {
        private static readonly ConditionalWeakTable<ColliderHandle<Vector2>, SpatialTestEvents2D> Sinks = new();
        public Action<CollisionPair<Vector2>> CollisionEnter;
        public Action<CollisionPair<Vector2>> CollisionExit;
        public Action<CollisionPair<Vector2>> TriggerEnter;
        public Action<CollisionPair<Vector2>> TriggerExit;
        public Action Disposed;
        public Action Disconnected;
        private ColliderHandle<Vector2> _owner;

        public static SpatialTestEvents2D For(ColliderHandle<Vector2> owner) => Sinks.GetValue(owner, _ => new());

        public static ColliderHandle2D Bind(CollisionSpace<Vector2> space, IColliderObject2D colliderObject,
            object subject)
            => Create(callbacks => (ColliderHandle2D)space.BindCollider(colliderObject, subject, callbacks));

        public static T Create<T>(Func<ColliderCallbacks<Vector2>, T> create) where T : ColliderHandle<Vector2>
        {
            var sink = new SpatialTestEvents2D();
            var callbacks = new ColliderCallbacks<Vector2>(
                collisionEnter: info => sink.Publish(sink.CollisionEnter, info),
                collisionExit: info => sink.Publish(sink.CollisionExit, info),
                triggerEnter: info => sink.Publish(sink.TriggerEnter, info),
                triggerExit: info => sink.Publish(sink.TriggerExit, info),
                disposed: () => sink.PublishDisposed(),
                disconnected: () => sink.Disconnected?.Invoke());
            var handle = create(callbacks);
            sink._owner = handle;
            Sinks.Add(handle, sink);
            return handle;
        }

        private void Publish(Action<CollisionPair<Vector2>> action, CollisionInfo<Vector2> info)
        {
            if (info.Contacts.Count == 0) return;
            var other = (ColliderHandle<Vector2>)info.Contacts[0].Handle;
            SpatialDispatch.Invoke(action, new CollisionPair<Vector2>(_owner, other),
                () => _owner.IsValid && other.IsValid, (_, exception) => throw exception);
        }

        private void PublishDisposed()
        {
            if (Disposed == null) return;
            var callbacks = new List<Action>();
            foreach (Action callback in Disposed.GetInvocationList()) callbacks.Add(callback);
            SpatialDispatch.Notify(callbacks);
        }
    }
}
