using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderHandle3D
    {
        object Subject { get; }
        uint Layers { get; }
        uint Masks { get; }
        IReadOnlyList<CollisionInfo3D> Others { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
    }

    public sealed class ColliderCallbacks3D
    {
        public Action<CollisionInfo3D> CollisionEnter { get; }
        public Action<CollisionInfo3D> CollisionStay { get; }
        public Action<CollisionInfo3D> CollisionExit { get; }
        public Action<CollisionInfo3D> TriggerEnter { get; }
        public Action<CollisionInfo3D> TriggerStay { get; }
        public Action<CollisionInfo3D> TriggerExit { get; }
        public Action Disposed { get; }


        public ColliderCallbacks3D(
            Action<CollisionInfo3D> collisionEnter = null,
            Action<CollisionInfo3D> collisionStay = null,
            Action<CollisionInfo3D> collisionExit = null,
            Action<CollisionInfo3D> triggerEnter = null,
            Action<CollisionInfo3D> triggerStay = null,
            Action<CollisionInfo3D> triggerExit = null,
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

        internal Action<CollisionInfo3D> Select(bool trigger, CollisionPhase phase) => trigger
            ? (phase == CollisionPhase.Enter ? TriggerEnter : phase == CollisionPhase.Exit ? TriggerExit : TriggerStay)
            : (phase == CollisionPhase.Enter ? CollisionEnter
                : phase == CollisionPhase.Exit ? CollisionExit : CollisionStay);
    }

    public readonly struct ContactPoint3D
    {
        public Vector3 Position { get; }
        public Vector3 Normal { get; }
        public float Separation { get; }


        public ContactPoint3D(Vector3 position, Vector3 normal, float separation)
        {
            SpatialValidation.Vector(position, nameof(position));
            SpatialValidation.Vector(normal, nameof(normal));
            SpatialValidation.Finite(separation, nameof(separation));
            Position = position;
            Normal = SpatialValidation.Direction(normal, nameof(normal));
            Separation = separation;
        }

        internal ContactPoint3D Reversed() => new(Position, -Normal, Separation);
    }

    public sealed class Contact3D
    {
        public IColliderHandle3D Handle { get; }
        public bool IsTrigger { get; }
        public IReadOnlyList<ContactPoint3D> ContactPoints { get; }
        internal uint Layers { get; }
        internal uint Masks { get; }


        internal Contact3D(ColliderHandle3D handle, bool trigger, IReadOnlyList<ContactPoint3D> points)
        {
            Handle = handle;
            IsTrigger = trigger;
            ContactPoints = points;
            Layers = handle.AppliedLayers;
            Masks = handle.AppliedMasks;
        }
    }

    public sealed class CollisionInfo3D
    {
        public object Subject { get; }
        public IReadOnlyList<Contact3D> Contacts { get; }
        public IReadOnlyList<ContactPoint3D> ContactPoints { get; }


        internal CollisionInfo3D(object subject, List<Contact3D> contacts)
        {
            Subject = subject;
            Contacts = contacts.AsReadOnly();
            ContactPoints = new PointList(Contacts);
        }

        private sealed class PointList : IReadOnlyList<ContactPoint3D>
        {
            private readonly IReadOnlyList<Contact3D> _contacts;
            public int Count { get; }
            public ContactPoint3D this[int index]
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

            public PointList(IReadOnlyList<Contact3D> contacts)
            {
                _contacts = contacts;
                foreach (var contact in contacts) Count += contact.ContactPoints.Count;
            }

            public IEnumerator<ContactPoint3D> GetEnumerator()
            {
                foreach (var contact in _contacts)
                    foreach (var point in contact.ContactPoints) yield return point;
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

    public sealed class CollisionView3D : IColliderHandle3D
    {
        public ColliderHandle3D Source { get; }
        public object Subject => Source.Subject;
        public uint Layers { get; }
        public uint Masks { get; }
        public bool IsValid => Source.IsValid;
        public bool IsDisposed => Source.IsDisposed;
        public IReadOnlyList<CollisionInfo3D> Others
        {
            get
            {
                var source = Source.Others;
                if (ReferenceEquals(source, _source)) return _others;
                var result = new List<CollisionInfo3D>();
                foreach (var info in source)
                {
                    var contacts = new List<Contact3D>();
                    foreach (var contact in info.Contacts)
                        if (SpatialFilter.Allows(Layers, Masks, contact.Layers, contact.Masks)) contacts.Add(contact);
                    if (contacts.Count != 0) result.Add(new CollisionInfo3D(info.Subject, contacts));
                }
                _source = source;
                return _others = result.AsReadOnly();
            }
        }
        private IReadOnlyList<CollisionInfo3D> _source;
        private IReadOnlyList<CollisionInfo3D> _others;


        internal CollisionView3D(ColliderHandle3D source, uint layers, uint masks) =>
            (Source, Layers, Masks) = (source, layers, masks);
    }
}
