using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderHandle
    {
        object Subject { get; }
        uint Layers { get; }
        uint Masks { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
    }

    public abstract class ColliderHandle : SpatialHandle, IColliderHandle
    {
        // Front
        public abstract object Subject { get; }
        public abstract uint Layers { get; set; }
        public abstract uint Masks { get; set; }

        // Internal
        internal bool IsBoundary { get; set; }
        private readonly List<Func<Action>> _connections = new();


        // Content
        protected ColliderHandle(Func<bool> isValid, Action release = null, Action disposed = null)
            : base(isValid, release, disposed) { }

        internal void RequireMutable()
        {
            ThrowIfInvalid();
            if (IsBoundary) throw new InvalidOperationException("Boundary colliders are managed by their space.");
        }

        internal Action ConnectLifetime(Func<Action> disconnect)
        {
            ThrowIfInvalid();
            _connections.Add(disconnect);
            return () => _connections.Remove(disconnect);
        }

        internal override void DetachConnections(List<Exception> errors, List<Action> callbacks)
        {
            var connections = _connections.ToArray();
            _connections.Clear();
            foreach (var disconnect in connections)
            {
                SpatialDispatch.Run(() =>
                {
                    // Disconnect every borrower before publishing any disposal notifications.
                    var notify = disconnect();
                    if (notify != null) callbacks.Add(notify);
                }, errors);
            }
        }
    }
}
