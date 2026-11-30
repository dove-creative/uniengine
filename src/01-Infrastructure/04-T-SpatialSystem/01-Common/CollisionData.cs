using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderHandle<P> : IColliderHandle
    {
        IReadOnlyList<CollisionInfo<P>> Collisions { get; }
    }

    public sealed class ColliderCallbacks<P>
    {
        public Action<CollisionInfo<P>> CollisionEnter { get; }
        public Action<CollisionInfo<P>> CollisionStay { get; }
        public Action<CollisionInfo<P>> CollisionExit { get; }
        public Action<CollisionInfo<P>> TriggerEnter { get; }
        public Action<CollisionInfo<P>> TriggerStay { get; }
        public Action<CollisionInfo<P>> TriggerExit { get; }
        public Action Disposed { get; }


        public ColliderCallbacks(
            Action<CollisionInfo<P>> collisionEnter = null,
            Action<CollisionInfo<P>> collisionStay = null,
            Action<CollisionInfo<P>> collisionExit = null,
            Action<CollisionInfo<P>> triggerEnter = null,
            Action<CollisionInfo<P>> triggerStay = null,
            Action<CollisionInfo<P>> triggerExit = null,
            Action disposed = null)
        {
            CollisionEnter = collisionEnter;
            CollisionStay = collisionStay;
            CollisionExit = collisionExit;
            TriggerEnter = triggerEnter;
            TriggerStay = triggerStay;
            TriggerExit = triggerExit;
            Disposed = disposed;
        }

        internal Action<CollisionInfo<P>> Select(bool trigger, CollisionPhase phase) => trigger
            ? (phase == CollisionPhase.Enter ? TriggerEnter : phase == CollisionPhase.Exit ? TriggerExit : TriggerStay)
            : (phase == CollisionPhase.Enter ? CollisionEnter
                : phase == CollisionPhase.Exit ? CollisionExit : CollisionStay);
    }

    public readonly struct ContactPoint<P>
    {
        public P Position { get; }
        public P Normal { get; }
        public float Separation { get; }


        public ContactPoint(P position, P normal, float separation)
        {
            SpatialVector<P>.Validate(position, nameof(position));
            SpatialVector<P>.Validate(normal, nameof(normal));
            SpatialValidation.Finite(separation, nameof(separation));
            Position = position;
            Normal = SpatialVector<P>.Direction(normal, nameof(normal));
            Separation = separation;
        }

        internal ContactPoint<P> Reversed() => new(Position, SpatialVector<P>.Negate(Normal), Separation);
    }

    public sealed class Contact<P>
    {
        public IColliderHandle<P> Handle { get; }
        public bool IsTrigger { get; }
        public IReadOnlyList<ContactPoint<P>> ContactPoints { get; }
        internal uint Layers { get; }
        internal uint Masks { get; }


        internal Contact(ColliderHandle<P> handle, bool trigger, IReadOnlyList<ContactPoint<P>> points)
        {
            Handle = handle;
            IsTrigger = trigger;
            ContactPoints = points;
            Layers = handle.AppliedLayers;
            Masks = handle.AppliedMasks;
        }
    }

    public sealed class CollisionInfo<P>
    {
        public object Subject { get; }
        public IReadOnlyList<Contact<P>> Contacts { get; }
        public IReadOnlyList<ContactPoint<P>> ContactPoints { get; }


        internal CollisionInfo(object subject, List<Contact<P>> contacts)
        {
            Subject = subject;
            Contacts = contacts.AsReadOnly();
            ContactPoints = new PointList(Contacts);
        }

        private sealed class PointList : IReadOnlyList<ContactPoint<P>>
        {
            private readonly IReadOnlyList<Contact<P>> _contacts;
            public int Count { get; }
            public ContactPoint<P> this[int index]
            {
                get
                {
                    if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
                    foreach (var contact in _contacts)
                    {
                        if (index < contact.ContactPoints.Count) return contact.ContactPoints[index];
                        index -= contact.ContactPoints.Count;
                    }
                    throw new ArgumentOutOfRangeException(nameof(index));
                }
            }

            public PointList(IReadOnlyList<Contact<P>> contacts)
            {
                _contacts = contacts;
                foreach (var contact in contacts) Count += contact.ContactPoints.Count;
            }

            public IEnumerator<ContactPoint<P>> GetEnumerator()
            {
                foreach (var contact in _contacts)
                    foreach (var point in contact.ContactPoints) yield return point;
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

    public sealed class CollisionView<P> : IColliderHandle<P>
    {
        public ColliderHandle<P> Source { get; }
        public object Subject => Source.Subject;
        public uint Layers { get; }
        public uint Masks { get; }
        public bool IsValid => Source.IsValid;
        public bool IsDisposed => Source.IsDisposed;
        public IReadOnlyList<CollisionInfo<P>> Collisions
        {
            get
            {
                var source = Source.Collisions;
                if (ReferenceEquals(source, _source)) return _collisions;
                var result = new List<CollisionInfo<P>>();
                foreach (var info in source)
                {
                    var contacts = new List<Contact<P>>();
                    foreach (var contact in info.Contacts)
                        if (SpatialFilter.Allows(Layers, Masks, contact.Layers, contact.Masks)) contacts.Add(contact);
                    if (contacts.Count != 0) result.Add(new CollisionInfo<P>(info.Subject, contacts));
                }
                _source = source;
                return _collisions = result.AsReadOnly();
            }
        }
        private IReadOnlyList<CollisionInfo<P>> _source;
        private IReadOnlyList<CollisionInfo<P>> _collisions;


        internal CollisionView(ColliderHandle<P> source, uint layers, uint masks) =>
            (Source, Layers, Masks) = (source, layers, masks);
    }
}
