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
        private static readonly ConditionalWeakTable<ColliderHandle2D, SpatialTestEvents2D> Sinks = new();
        public Action<CollisionPair2D> CollisionEnter;
        public Action<CollisionPair2D> CollisionExit;
        public Action<CollisionPair2D> TriggerEnter;
        public Action<CollisionPair2D> TriggerExit;
        public Action Disposed;
        private ColliderHandle2D _owner;

        public static SpatialTestEvents2D For(ColliderHandle2D owner) => Sinks.GetValue(owner, _ => new());

        public static ColliderHandle2D Bind(CollisionSpace2D space, IColliderComponent2D component, object subject)
            => Create(callbacks => space.BindCollider(component, subject, callbacks));

        public static T Create<T>(Func<ColliderCallbacks2D, T> create) where T : ColliderHandle2D
        {
            var sink = new SpatialTestEvents2D();
            var callbacks = new ColliderCallbacks2D(
                collisionEnter: info => sink.Publish(sink.CollisionEnter, info),
                collisionExit: info => sink.Publish(sink.CollisionExit, info),
                triggerEnter: info => sink.Publish(sink.TriggerEnter, info),
                triggerExit: info => sink.Publish(sink.TriggerExit, info),
                disposed: () => sink.PublishDisposed());
            var handle = create(callbacks);
            sink._owner = handle;
            Sinks.Add(handle, sink);
            return handle;
        }

        private void Publish(Action<CollisionPair2D> action, CollisionInfo2D info)
        {
            if (info.Contacts.Count == 0) return;
            var other = (ColliderHandle2D)info.Contacts[0].Handle;
            SpatialDispatch.Invoke(action, new CollisionPair2D(_owner, other),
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
