using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderHandle2D
    {
        object Subject { get; }
        uint Layers { get; }
        uint Masks { get; }
        IReadOnlyList<CollisionInfo2D> Others { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
    }

    public sealed class ColliderCallbacks2D
    {
        public Action<CollisionInfo2D> CollisionEnter { get; }
        public Action<CollisionInfo2D> CollisionStay { get; }
        public Action<CollisionInfo2D> CollisionExit { get; }
        public Action<CollisionInfo2D> TriggerEnter { get; }
        public Action<CollisionInfo2D> TriggerStay { get; }
        public Action<CollisionInfo2D> TriggerExit { get; }
        public Action Disposed { get; }


        public ColliderCallbacks2D(
            Action<CollisionInfo2D> collisionEnter = null,
            Action<CollisionInfo2D> collisionStay = null,
            Action<CollisionInfo2D> collisionExit = null,
            Action<CollisionInfo2D> triggerEnter = null,
            Action<CollisionInfo2D> triggerStay = null,
            Action<CollisionInfo2D> triggerExit = null,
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

        internal Action<CollisionInfo2D> Select(bool trigger, CollisionPhase phase) => trigger
            ? (phase == CollisionPhase.Enter ? TriggerEnter : phase == CollisionPhase.Exit ? TriggerExit : TriggerStay)
            : (phase == CollisionPhase.Enter ? CollisionEnter
                : phase == CollisionPhase.Exit ? CollisionExit : CollisionStay);
    }

    public readonly struct ContactPoint2D
    {
        public Vector2 Position { get; }
        public Vector2 Normal { get; }
        public float Separation { get; }


        public ContactPoint2D(Vector2 position, Vector2 normal, float separation)
        {
            SpatialValidation.Vector(position, nameof(position));
            SpatialValidation.Vector(normal, nameof(normal));
            SpatialValidation.Finite(separation, nameof(separation));
            Position = position;
            Normal = SpatialValidation.Direction(normal, nameof(normal));
            Separation = separation;
        }

        internal ContactPoint2D Reversed() => new(Position, -Normal, Separation);
    }

    public sealed class Contact2D
    {
        public IColliderHandle2D Handle { get; }
        public bool IsTrigger { get; }
        public IReadOnlyList<ContactPoint2D> ContactPoints { get; }
        internal uint Layers { get; }
        internal uint Masks { get; }


        internal Contact2D(ColliderHandle2D handle, bool trigger, IReadOnlyList<ContactPoint2D> points)
        {
            Handle = handle;
            IsTrigger = trigger;
            ContactPoints = points;
            Layers = handle.AppliedLayers;
            Masks = handle.AppliedMasks;
        }
    }

    public sealed class CollisionInfo2D
    {
        public object Subject { get; }
        public IReadOnlyList<Contact2D> Contacts { get; }
        public IReadOnlyList<ContactPoint2D> ContactPoints { get; }


        internal CollisionInfo2D(object subject, List<Contact2D> contacts)
        {
            Subject = subject;
            Contacts = contacts.AsReadOnly();
            ContactPoints = new PointList(Contacts);
        }

        private sealed class PointList : IReadOnlyList<ContactPoint2D>
        {
            private readonly IReadOnlyList<Contact2D> _contacts;
            public int Count { get; }
            public ContactPoint2D this[int index]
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

            public PointList(IReadOnlyList<Contact2D> contacts)
            {
                _contacts = contacts;
                foreach (var contact in contacts) Count += contact.ContactPoints.Count;
            }

            public IEnumerator<ContactPoint2D> GetEnumerator()
            {
                foreach (var contact in _contacts)
                    foreach (var point in contact.ContactPoints) yield return point;
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

    public sealed class CollisionView2D : IColliderHandle2D
    {
        public ColliderHandle2D Source { get; }
        public object Subject => Source.Subject;
        public uint Layers { get; }
        public uint Masks { get; }
        public bool IsValid => Source.IsValid;
        public bool IsDisposed => Source.IsDisposed;
        public IReadOnlyList<CollisionInfo2D> Others
        {
            get
            {
                var source = Source.Others;
                if (ReferenceEquals(source, _source)) return _others;
                var result = new List<CollisionInfo2D>();
                foreach (var info in source)
                {
                    var contacts = new List<Contact2D>();
                    foreach (var contact in info.Contacts)
                        if (SpatialFilter.Allows(Layers, Masks, contact.Layers, contact.Masks)) contacts.Add(contact);
                    if (contacts.Count != 0) result.Add(new CollisionInfo2D(info.Subject, contacts));
                }
                _source = source;
                return _others = result.AsReadOnly();
            }
        }
        private IReadOnlyList<CollisionInfo2D> _source;
        private IReadOnlyList<CollisionInfo2D> _others;


        internal CollisionView2D(ColliderHandle2D source, uint layers, uint masks) =>
            (Source, Layers, Masks) = (source, layers, masks);
    }
}
