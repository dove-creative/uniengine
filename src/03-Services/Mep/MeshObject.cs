using System;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.Mep
{
    // Anything that reports changes: a Model, an Element, or a part of one. The event hub is created on first use,
    // so the cost of events follows the number of listeners and not the size of the mesh.
    public abstract class MeshObject : IEventSubject<MeshChange>
    {
        // Property
        public bool IsDisposed { get; internal set; }
        public IEventHub<MeshChange> EventHub
        {
            get
            {
                if (_eventHub != null) return _eventHub;
                ThrowIfDisposed();

                _eventHub = new EventHub<MeshChange>(this);
                OnObserved();

                return _eventHub;
            }
        }

        // Internal
        internal bool IsObserved => _eventHub != null;
        private EventHub<MeshChange> _eventHub;


        // Content
        internal MeshObject() { }

        private protected virtual void OnObserved() { }

        internal void Report(MeshEvents type, MeshObject other = null) =>
            _eventHub?.Update(new MeshChange(type, other));
        internal void ReleaseListeners() => _eventHub?.Dispose();

        internal void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
        }

        public abstract void Dispose();
    }
}
