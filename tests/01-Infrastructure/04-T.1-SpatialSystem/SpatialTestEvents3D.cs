using System.Numerics;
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
        private static readonly ConditionalWeakTable<ColliderHandle<Vector3>, SpatialTestEvents3D> Sinks = new();
        public Action<CollisionPair<Vector3>> CollisionEnter;
        public Action<CollisionPair<Vector3>> CollisionExit;
        public Action<CollisionPair<Vector3>> TriggerEnter;
        public Action<CollisionPair<Vector3>> TriggerExit;
        public Action Disposed;
        public Action Disconnected;
        private ColliderHandle<Vector3> _owner;

        public static SpatialTestEvents3D For(ColliderHandle<Vector3> owner) => Sinks.GetValue(owner, _ => new());

        public static ColliderHandle3D Bind(CollisionSpace<Vector3> space, IColliderObject3D colliderObject,
            object subject)
            => Create(callbacks => (ColliderHandle3D)space.BindCollider(colliderObject, subject, callbacks));

        public static T Create<T>(Func<ColliderCallbacks<Vector3>, T> create) where T : ColliderHandle<Vector3>
        {
            var sink = new SpatialTestEvents3D();
            var callbacks = new ColliderCallbacks<Vector3>(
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

        private void Publish(Action<CollisionPair<Vector3>> action, CollisionInfo<Vector3> info)
        {
            if (info.Contacts.Count == 0) return;
            var other = (ColliderHandle<Vector3>)info.Contacts[0].Handle;
            SpatialDispatch.Invoke(action, new CollisionPair<Vector3>(_owner, other),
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
