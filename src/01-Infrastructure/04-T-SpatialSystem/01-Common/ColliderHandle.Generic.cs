using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderHandle<P> : ColliderHandle, IColliderHandle<P>
    {
        // Front
        public CollisionSpace<P> Space { get; }
        public IColliderObject<P> ColliderObject { get; }
        public override object Subject { get; }
        public override uint Layers
        {
            get { ThrowIfInvalid(); return _pendingLayers ?? AppliedLayers; }
            set { RequireMutable(); _pendingLayers = value; _filterRequest++; }
        }
        public override uint Masks
        {
            get { ThrowIfInvalid(); return _pendingMasks ?? AppliedMasks; }
            set { RequireMutable(); _pendingMasks = value; _filterRequest++; }
        }
        public IReadOnlyList<CollisionInfo<P>> Collisions { get { ThrowIfInvalid(); return _collisions; } }
        public bool Enabled
        {
            get { ThrowIfInvalid(); return _pendingEnabled ?? ReadBinding(_bindings.Enabled.Read); }
            set
            {
                RequireMutable();
                _pendingEnabled = value;
                _enabledRequest++;
            }
        }
        public bool IsTrigger
        {
            get { ThrowIfInvalid(); return _pendingTrigger ?? ReadBinding(_bindings.IsTrigger.Read); }
            set
            {
                RequireMutable();
                _pendingTrigger = value;
                _triggerRequest++;
            }
        }

        // Internal
        internal Dictionary<(ColliderHandle<P> Other, bool Trigger), CollisionRelation<P>> Relations { get; } = new();
        internal bool Active { get; private set; } = true;
        internal bool AppliedTrigger { get; private set; }
        internal uint AppliedLayers { get; private set; }
        internal uint AppliedMasks { get; private set; }
        internal long ActiveRevision { get; private set; }
        internal long TriggerRevision { get; private set; }
        protected override bool OwnerValid => Space.IsValid;
        private IReadOnlyList<CollisionInfo<P>> _collisions = Array.Empty<CollisionInfo<P>>();
        private readonly HashSet<object> _enteredCollision = new(SpatialSubjectComparer.Instance);
        private readonly HashSet<object> _enteredTrigger = new(SpatialSubjectComparer.Instance);
        private ColliderCallbacks<P> _callbacks;
        private bool _prepared;
        private bool _initialFilter = true;
        private bool? _pendingEnabled;
        private bool? _pendingTrigger;
        private bool? _nextEnabled;
        private bool? _nextTrigger;
        private uint? _pendingLayers;
        private uint? _pendingMasks;
        private uint? _nextLayers;
        private uint? _nextMasks;
        private long _filterRequest;
        private long _frozenFilterRequest;
        private long _enabledRequest;
        private long _triggerRequest;
        private long _frozenEnabledRequest;
        private long _frozenTriggerRequest;
        private ColliderBindings _bindings;


        // Content
        public ColliderHandle(CollisionSpace<P> space, IColliderObject<P> colliderObject, object subject,
            ColliderCallbacks<P> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
            : base(Validate(space, colliderObject, subject), colliderObject.Dispose, callbacks?.Disposed)
        {
            Space = space;
            ColliderObject = colliderObject;
            Subject = subject;
            AppliedLayers = layers;
            AppliedMasks = masks;
            _callbacks = callbacks;
            _bindings = colliderObject.Bindings;
            colliderObject.Connect(this);
            space.RegisterCollider(this, colliderObject);
            colliderObject.Disposed += Dispose;
        }

        private static Func<bool> Validate(CollisionSpace<P> space, IColliderObject<P> colliderObject, object subject)
        {
            SpatialValidation.Required(space, nameof(space));
            SpatialValidation.Required(colliderObject, nameof(colliderObject));
            SpatialValidation.Required(subject, nameof(subject));
            if (!space.IsValid) throw new ObjectDisposedException(nameof(space));
            if (!colliderObject.IsValid) throw new ObjectDisposedException(nameof(colliderObject));
            if (!ReferenceEquals(space.Agency, colliderObject.Agency))
                throw new ArgumentException("The collider object belongs to another agency.", nameof(colliderObject));
            if (colliderObject.Handle != null)
                throw new InvalidOperationException("The collider object is already connected.");
            return () => colliderObject.IsValid;
        }

        public CollisionView<P> Filtered(uint layers = uint.MaxValue, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            return new CollisionView<P>(this, layers, masks);
        }

        internal bool Allows(ColliderHandle<P> other) =>
            SpatialFilter.Allows(AppliedLayers, AppliedMasks, other.AppliedLayers, other.AppliedMasks);

        internal void FreezeSettings()
        {
            _enteredCollision.Clear();
            _enteredTrigger.Clear();
            _nextLayers = _pendingLayers;
            _nextMasks = _pendingMasks;
            _frozenFilterRequest = _filterRequest;
            _nextEnabled = _pendingEnabled;
            _nextTrigger = _pendingTrigger;
            _frozenEnabledRequest = _enabledRequest;
            _frozenTriggerRequest = _triggerRequest;
        }

        internal void ApplySettings()
        {
            TryRunBinding(() =>
            {
                if (_initialFilter || _nextLayers.HasValue || _nextMasks.HasValue)
                {
                    AppliedLayers = _nextLayers ?? AppliedLayers;
                    AppliedMasks = _nextMasks ?? AppliedMasks;
                    _bindings.SetFilter(AppliedLayers, AppliedMasks);
                    _initialFilter = false;
                    if (_filterRequest == _frozenFilterRequest) _pendingLayers = _pendingMasks = null;
                }
                if (_nextEnabled.HasValue)
                {
                    _bindings.Enabled.Write(_nextEnabled.Value);
                    if (_enabledRequest == _frozenEnabledRequest) _pendingEnabled = null;
                }
                if (_nextTrigger.HasValue)
                {
                    _bindings.IsTrigger.Write(_nextTrigger.Value);
                    if (_triggerRequest == _frozenTriggerRequest) _pendingTrigger = null;
                }
            });
        }

        internal void Prepare()
        {
            TryRunBinding(() =>
            {
                _bindings.Prepare?.Invoke();
                if (IsDisposed) return;
                var active = _bindings.Enabled.Read() && (_bindings.IsActive?.Invoke() ?? true);
                var trigger = _bindings.IsTrigger.Read();

                // The first observation only learns how the object was created.
                if (_prepared && active != Active) ActiveRevision++;
                if (_prepared && trigger != AppliedTrigger) TriggerRevision++;
                _prepared = true;
                Active = active;
                AppliedTrigger = trigger;
            });
        }


        internal void RebuildCollisions()
        {
            var groups = new Dictionary<object, List<Contact<P>>>(SpatialSubjectComparer.Instance);
            foreach (var entry in Relations)
            {
                var other = entry.Key.Other;
                if (!groups.TryGetValue(other.Subject, out var contacts))
                    groups.Add(other.Subject, contacts = new List<Contact<P>>());
                contacts.Add(new Contact<P>(other, entry.Key.Trigger, entry.Value.PointsFor(this)));
            }
            var infos = new List<CollisionInfo<P>>(groups.Count);
            foreach (var group in groups) infos.Add(new CollisionInfo<P>(group.Key, group.Value));
            _collisions = infos.AsReadOnly();
        }

        internal CollisionInfo<P> Info(object subject, bool trigger)
        {
            foreach (var info in _collisions)
            {
                if (!ReferenceEquals(info.Subject, subject)) continue;
                var contacts = new List<Contact<P>>();
                foreach (var contact in info.Contacts)
                    if (contact.IsTrigger == trigger) contacts.Add(contact);
                return contacts.Count == 0 ? null : new CollisionInfo<P>(subject, contacts);
            }
            return null;
        }

        internal void Publish(CollisionInfo<P> info, bool trigger, CollisionPhase phase)
        {
            if (info == null || !IsValid) return;
            if (phase == CollisionPhase.Enter) (trigger ? _enteredTrigger : _enteredCollision).Add(info.Subject);
            bool Active()
            {
                if (!IsValid || !Space.IsValid) return false;
                foreach (var contact in info.Contacts) if (!contact.Handle.IsValid) return false;
                return true;
            }
            SpatialDispatch.Invoke(_callbacks?.Select(trigger, phase), info, Active, (_, exception) =>
            {
                var partners = new HashSet<SpatialHandle>();
                foreach (var contact in info.Contacts) partners.Add((ColliderHandle<P>)contact.Handle);
                partners.Remove(this);
                var values = new SpatialHandle[partners.Count];
                partners.CopyTo(values);
                Fail(exception, values);
            });
        }

        internal void PublishStays()
        {
            var snapshot = _collisions;
            foreach (var info in snapshot)
            {
                if (!IsValid) return;
                if (!_enteredCollision.Contains(info.Subject)) Publish(Info(info.Subject, false), false,
                    CollisionPhase.Stay);
                if (!_enteredTrigger.Contains(info.Subject)) Publish(Info(info.Subject, true), true,
                    CollisionPhase.Stay);
            }
        }

        protected override void OnDispose()
        {
            _callbacks = null;
            _bindings = null;
            ColliderObject.Disposed -= Dispose;
            Space.Unregister(this);
            _collisions = Array.Empty<CollisionInfo<P>>();
            _enteredCollision.Clear();
            _enteredTrigger.Clear();
        }
    }

    internal sealed class CollisionRelation<P>
    {
        public CollisionNotification<P> Start { get; }
        public bool Ended { get; set; }
        private IReadOnlyList<ContactPoint<P>> _points;
        private IReadOnlyList<ContactPoint<P>> _reversed;

        public CollisionRelation(CollisionNotification<P> start)
        {
            Start = start;
            SetPoints(start.ContactPoints);
        }

        public void SetPoints(IReadOnlyList<ContactPoint<P>> points)
        {
            _points = points;
            var reversed = new List<ContactPoint<P>>(points.Count);
            foreach (var point in points) reversed.Add(point.Reversed());
            _reversed = reversed.AsReadOnly();
        }

        public IReadOnlyList<ContactPoint<P>> PointsFor(ColliderHandle<P> owner) =>
            ReferenceEquals(Start.Pair.First, owner) ? _points : _reversed;
    }
}
