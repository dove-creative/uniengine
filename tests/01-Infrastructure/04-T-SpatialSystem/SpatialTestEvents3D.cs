using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Tests
{
    // Each recorder is supplied through one immutable constructor callback bundle.
    // Mutable listeners belong to the test sink, never to the production handle.
    internal sealed class SpatialTestEvents3D
    {
        private static readonly ConditionalWeakTable<ColliderHandle3D, SpatialTestEvents3D> Sinks = new();
        public Action<CollisionPair3D> CollisionEnter;
        public Action<CollisionPair3D> CollisionExit;
        public Action<CollisionPair3D> TriggerEnter;
        public Action<CollisionPair3D> TriggerExit;
        public Action Disposed;
        private ColliderHandle3D _owner;

        public static SpatialTestEvents3D For(ColliderHandle3D owner) => Sinks.GetValue(owner, _ => new());

        public static ColliderHandle3D Bind(CollisionSpace3D space, IColliderComponent3D component, object subject)
            => Create(callbacks => space.BindCollider(component, subject, callbacks));

        public static T Create<T>(Func<ColliderCallbacks3D, T> create) where T : ColliderHandle3D
        {
            var sink = new SpatialTestEvents3D();
            var callbacks = new ColliderCallbacks3D(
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

        private void Publish(Action<CollisionPair3D> action, CollisionInfo3D info)
        {
            if (info.Contacts.Count == 0) return;
            var other = (ColliderHandle3D)info.Contacts[0].Handle;
            SpatialDispatch.Invoke(action, new CollisionPair3D(_owner, other),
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
