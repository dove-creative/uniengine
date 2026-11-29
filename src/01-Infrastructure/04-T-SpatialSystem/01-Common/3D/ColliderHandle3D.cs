using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderHandle3D : SpatialHandle, IColliderHandle3D
    {
        // Front
        public CollisionSpace3D Space { get; }
        public IColliderComponent3D Component { get; }
        public object Subject { get; }
        public uint Layers
        {
            get { ThrowIfInvalid(); return _pendingLayers ?? AppliedLayers; }
            set { ThrowIfInvalid(); _pendingLayers = value; _filterRequest++; }
        }
        public uint Masks
        {
            get { ThrowIfInvalid(); return _pendingMasks ?? AppliedMasks; }
            set { ThrowIfInvalid(); _pendingMasks = value; _filterRequest++; }
        }
        public IReadOnlyList<CollisionInfo3D> Others { get { ThrowIfInvalid(); return _others; } }
        public Transform3D Pose
        {
            get { ThrowIfInvalid(); return ReadBinding(_bindings.Pose.Read); }
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Pose(value, nameof(value));
                WriteBinding(() => _bindings.Pose.Write(value));
            }
        }
        public bool Enabled
        {
            get { ThrowIfInvalid(); return _pendingEnabled ?? ReadBinding(_bindings.Enabled.Read); }
            set
            {
                ThrowIfInvalid();
                _pendingEnabled = value;
                _enabledRequest++;
            }
        }
        public bool IsTrigger
        {
            get { ThrowIfInvalid(); return _pendingTrigger ?? ReadBinding(_bindings.IsTrigger.Read); }
            set
            {
                ThrowIfInvalid();
                _pendingTrigger = value;
                _triggerRequest++;
            }
        }

        // Internal
        internal Dictionary<(ColliderHandle3D Other, bool Trigger), CollisionRelation3D> Relations { get; } = new();
        internal bool Active { get; private set; } = true;
        internal bool AppliedTrigger { get; private set; }
        internal uint AppliedLayers { get; private set; }
        internal uint AppliedMasks { get; private set; }
        internal long ActiveRevision { get; private set; }
        internal long TriggerRevision { get; private set; }
        protected override bool OwnerValid => Space.IsValid;
        private IReadOnlyList<CollisionInfo3D> _others = Array.Empty<CollisionInfo3D>();
        private readonly HashSet<object> _enteredCollision = new(SpatialSubjectComparer.Instance);
        private readonly HashSet<object> _enteredTrigger = new(SpatialSubjectComparer.Instance);
        private ColliderCallbacks3D _callbacks;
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
        private ColliderBindings3D _bindings;


        // Content
        public ColliderHandle3D(CollisionSpace3D space, IColliderComponent3D component, object subject,
            ColliderCallbacks3D callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
            : base(Validate(space, component, subject), component.Dispose, callbacks?.Disposed)
        {
            Space = space;
            Component = component;
            Subject = subject;
            AppliedLayers = layers;
            AppliedMasks = masks;
            _callbacks = callbacks;
            _bindings = component.Bindings;
            component.Connect(this);
            space.RegisterCollider(this, component);
            component.Disposed += Dispose;
        }

        private static Func<bool> Validate(CollisionSpace3D space, IColliderComponent3D component, object subject)
        {
            SpatialValidation.Required(space, nameof(space));
            SpatialValidation.Required(component, nameof(component));
            SpatialValidation.Required(subject, nameof(subject));
            if (!space.IsValid) throw new ObjectDisposedException(nameof(space));
            if (!component.IsValid) throw new ObjectDisposedException(nameof(component));
            if (!ReferenceEquals(space.Agency, component.Agency))
                throw new ArgumentException("The component belongs to another agency.", nameof(component));
            if (component.Handle != null) throw new InvalidOperationException("The component is already connected.");
            return () => component.IsValid;
        }

        public CollisionView3D Filtered(uint layers = uint.MaxValue, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            return new CollisionView3D(this, layers, masks);
        }

        internal bool Allows(ColliderHandle3D other) =>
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


        internal void RebuildOthers()
        {
            var groups = new Dictionary<object, List<Contact3D>>(SpatialSubjectComparer.Instance);
            foreach (var entry in Relations)
            {
                var other = entry.Key.Other;
                if (!groups.TryGetValue(other.Subject, out var contacts))
                    groups.Add(other.Subject, contacts = new List<Contact3D>());
                contacts.Add(new Contact3D(other, entry.Key.Trigger, entry.Value.PointsFor(this)));
            }
            var infos = new List<CollisionInfo3D>(groups.Count);
            foreach (var group in groups) infos.Add(new CollisionInfo3D(group.Key, group.Value));
            _others = infos.AsReadOnly();
        }

        internal CollisionInfo3D Info(object subject, bool trigger)
        {
            foreach (var info in _others)
            {
                if (!ReferenceEquals(info.Subject, subject)) continue;
                var contacts = new List<Contact3D>();
                foreach (var contact in info.Contacts)
                    if (contact.IsTrigger == trigger) contacts.Add(contact);
                return contacts.Count == 0 ? null : new CollisionInfo3D(subject, contacts);
            }
            return null;
        }

        internal void Publish(CollisionInfo3D info, bool trigger, CollisionPhase phase)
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
                foreach (var contact in info.Contacts) partners.Add((ColliderHandle3D)contact.Handle);
                partners.Remove(this);
                var values = new SpatialHandle[partners.Count];
                partners.CopyTo(values);
                Fail(exception, values);
            });
        }

        internal void PublishStays()
        {
            var snapshot = _others;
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
            Component.Disposed -= Dispose;
            Space.Unregister(this);
            _others = Array.Empty<CollisionInfo3D>();
            _enteredCollision.Clear();
            _enteredTrigger.Clear();
        }
    }

    internal sealed class CollisionRelation3D
    {
        public CollisionNotification3D Start { get; }
        public bool Ended { get; set; }
        private IReadOnlyList<ContactPoint3D> _points;
        private IReadOnlyList<ContactPoint3D> _reversed;

        public CollisionRelation3D(CollisionNotification3D start)
        {
            Start = start;
            SetPoints(start.ContactPoints);
        }

        public void SetPoints(IReadOnlyList<ContactPoint3D> points)
        {
            _points = points;
            var reversed = new List<ContactPoint3D>(points.Count);
            foreach (var point in points) reversed.Add(point.Reversed());
            _reversed = reversed.AsReadOnly();
        }

        public IReadOnlyList<ContactPoint3D> PointsFor(ColliderHandle3D owner) =>
            ReferenceEquals(Start.Pair.First, owner) ? _points : _reversed;
    }
}
