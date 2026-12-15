using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public sealed class CollisionView<TPosition> : IColliderHandle<TPosition>
    {
        public ColliderHandle<TPosition> Source { get; }
        public object Subject => Source.Subject;
        public IReadOnlyList<string> Tags => Source.Tags;
        public uint Layers { get; }
        public uint Masks { get; }
        public bool IsValid => Source.IsValid;
        public bool IsDisposed => Source.IsDisposed;
        public IReadOnlyList<CollisionInfo<TPosition>> Collisions
        {
            get
            {
                var source = Source.Collisions;
                if (ReferenceEquals(source, _source)) return _collisions;
                var result = new List<CollisionInfo<TPosition>>();
                foreach (var info in source)
                {
                    var contacts = new List<Contact<TPosition>>();
                    foreach (var contact in info.Contacts)
                        if (SpatialFilter.Allows(Layers, Masks, contact.Layers, contact.Masks)) contacts.Add(contact);
                    if (contacts.Count != 0) result.Add(new CollisionInfo<TPosition>(info.Subject, contacts));
                }
                _source = source;
                return _collisions = result.AsReadOnly();
            }
        }
        private IReadOnlyList<CollisionInfo<TPosition>> _source;
        private IReadOnlyList<CollisionInfo<TPosition>> _collisions;


        internal CollisionView(ColliderHandle<TPosition> source, uint layers, uint masks) =>
            (Source, Layers, Masks) = (source, layers, masks);
    }
}
