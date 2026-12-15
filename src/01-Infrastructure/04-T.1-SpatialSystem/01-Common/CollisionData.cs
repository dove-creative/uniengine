using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderHandle<TPosition> : IColliderHandle
    {
        IReadOnlyList<CollisionInfo<TPosition>> Collisions { get; }
    }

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

    public readonly struct ContactPoint<TPosition>
    {
        public TPosition Position { get; }
        public TPosition Normal { get; }
        public float Separation { get; }


        public ContactPoint(TPosition position, TPosition normal, float separation)
        {
            SpatialVector<TPosition>.Validate(position, nameof(position));
            SpatialVector<TPosition>.Validate(normal, nameof(normal));
            SpatialValidation.Finite(separation, nameof(separation));
            Position = position;
            Normal = SpatialVector<TPosition>.Direction(normal, nameof(normal));
            Separation = separation;
        }

        internal ContactPoint<TPosition> Reversed() =>
            new(Position, SpatialVector<TPosition>.Negate(Normal), Separation);
    }

    public sealed class Contact<TPosition>
    {
        public IColliderHandle<TPosition> Handle { get; }
        public bool IsTrigger { get; }
        public IReadOnlyList<ContactPoint<TPosition>> ContactPoints { get; }
        internal uint Layers { get; }
        internal uint Masks { get; }


        internal Contact(ColliderHandle<TPosition> handle, bool trigger, IReadOnlyList<ContactPoint<TPosition>> points)
        {
            Handle = handle;
            IsTrigger = trigger;
            ContactPoints = points;
            Layers = handle.AppliedLayers;
            Masks = handle.AppliedMasks;
        }
    }

    public sealed class CollisionInfo<TPosition>
    {
        public object Subject { get; }
        public IReadOnlyList<Contact<TPosition>> Contacts { get; }
        public IReadOnlyList<ContactPoint<TPosition>> ContactPoints { get; }


        internal CollisionInfo(object subject, List<Contact<TPosition>> contacts)
        {
            Subject = subject;
            Contacts = contacts.AsReadOnly();
            ContactPoints = new PointList(Contacts);
        }

        private sealed class PointList : IReadOnlyList<ContactPoint<TPosition>>
        {
            private readonly IReadOnlyList<Contact<TPosition>> _contacts;
            public int Count { get; }
            public ContactPoint<TPosition> this[int index]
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

            public PointList(IReadOnlyList<Contact<TPosition>> contacts)
            {
                _contacts = contacts;
                foreach (var contact in contacts) Count += contact.ContactPoints.Count;
            }

            public IEnumerator<ContactPoint<TPosition>> GetEnumerator()
            {
                foreach (var contact in _contacts)
                    foreach (var point in contact.ContactPoints) yield return point;
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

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
