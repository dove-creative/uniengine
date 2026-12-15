using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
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


        internal Contact(IColliderHandle<TPosition> handle, uint layers, uint masks, bool trigger,
            IReadOnlyList<ContactPoint<TPosition>> points)
        {
            Handle = handle;
            Layers = layers;
            Masks = masks;
            IsTrigger = trigger;
            ContactPoints = points;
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
}
