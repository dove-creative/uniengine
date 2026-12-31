using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderHandle<TPosition> : ColliderHandle, IColliderHandle<TPosition>
    {
        // Front
        public CollisionSpace<TPosition> Space { get; }
        public IColliderObject<TPosition> ColliderObject { get; private set; }
        public bool IsConnected => IsValid && ColliderObject != null;
        public override object Subject { get; }
        public override uint Layers
        {
            get { ThrowIfInvalid(); return _pendingLayers ?? AppliedLayers; }
            set
            {
                RequireMutable();
                SpatialValidation.SingleLayer(value, nameof(value));
                _pendingLayers = value;
                _filterRequest++;
            }
        }
        public override uint Masks
        {
            get { ThrowIfInvalid(); return _pendingMasks ?? AppliedMasks; }
            set { RequireMutable(); _pendingMasks = value; _filterRequest++; }
        }
        public IReadOnlyList<CollisionInfo<TPosition>> Collisions
        { get { ThrowIfInvalid(); return CurrentCollisions; } }
        public bool Enabled
        {
            get { ThrowIfInvalid(); return _pendingEnabled ?? ReadConnected(bindings => bindings.Enabled.Read()); }
            set
            {
                RequireMutable();
                _pendingEnabled = value;
                _enabledRequest++;
            }
        }
        public bool IsTrigger
        {
            get { ThrowIfInvalid(); return _pendingTrigger ?? ReadConnected(bindings => bindings.IsTrigger.Read()); }
            set
            {
                RequireMutable();
                _pendingTrigger = value;
                _triggerRequest++;
            }
        }

        // Internal
        internal Dictionary<(ColliderHandle<TPosition> Other, bool Trigger), CollisionRelation<TPosition>> Relations
        { get; } = new();
        internal bool Active { get; private set; } = true;
        internal bool AppliedTrigger { get; private set; }
        internal uint AppliedLayers { get; private set; }
        internal uint AppliedMasks { get; private set; }
        internal long ActiveRevision { get; private set; }
        internal long TriggerRevision { get; private set; }
        // Creates the object this handle owns once its space is connected.
        internal Func<IColliderObject<TPosition>> CreateObject { get; set; }
        protected override bool OwnerValid => Space.IsValid;
        // Orders the colliders a query finds at the same distance; only 2D handles have a Z of their own.
        internal virtual float QueryZ => 0f;
        // Built on the first read after the relations changed.
        private IReadOnlyList<CollisionInfo<TPosition>> CurrentCollisions => _collisions ??= BuildCollisions();
        private IReadOnlyList<CollisionInfo<TPosition>> _collisions = Array.Empty<CollisionInfo<TPosition>>();
        private readonly HashSet<object> _enteredCollision = new(SpatialSubjectComparer.Instance);
        private readonly HashSet<object> _enteredTrigger = new(SpatialSubjectComparer.Instance);
        private readonly List<IColliderValue> _values = new();
        private ColliderCallbacks<TPosition> _callbacks;
        private bool _connectedOnce;
        private bool _ownsObject;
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
        // A layer kept by the engine object is the one in use, whoever changed it.
        private uint ObjectLayers => IsBoundary ? AppliedLayers : ColliderObject?.Layers ?? AppliedLayers;


        // Content --------------------
        // Construction
        public ColliderHandle(CollisionSpace<TPosition> space, object subject,
            ColliderCallbacks<TPosition> callbacks = null, uint? layers = null, uint masks = uint.MaxValue)
            : base(Validate(space, subject), null, callbacks?.Disposed)
        {
            if (layers.HasValue) SpatialValidation.SingleLayer(layers.Value, nameof(layers));
            Space = space;
            Subject = subject;
            AppliedLayers = layers ?? 1U;
            _pendingLayers = layers;
            AppliedMasks = masks;
            _callbacks = callbacks;
            space.Register(this);
        }

        private static Func<bool> Validate(CollisionSpace<TPosition> space, object subject)
        {
            SpatialValidation.Required(space, nameof(space));
            SpatialValidation.Required(subject, nameof(subject));
            if (!space.IsValid) throw new ObjectDisposedException(nameof(space));
            return () => true;
        }

        // Makes this the handle of a wall, which meets every layer.
        internal void MakeBoundary()
        {
            IsBoundary = true;
            AppliedLayers = uint.MaxValue;
        }

        // Connection
        public void Connect(IColliderObject<TPosition> colliderObject)
        {
            RequireMutable();
            Attach(colliderObject, false);
        }

        internal void Attach(IColliderObject<TPosition> colliderObject, bool owned)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(colliderObject, nameof(colliderObject));
            if (_connectedOnce) throw new InvalidOperationException("A collider handle can be connected only once.");
            if (!Space.IsConnected || !ReferenceEquals(Space.Agency, colliderObject.Agency))
            {
                throw new ArgumentException("The collider object must belong to the agency of the connected space.",
                    nameof(colliderObject));
            }
            if (!colliderObject.IsValid) throw new ObjectDisposedException(nameof(colliderObject));

            var bindings = colliderObject.Bindings;
            if (bindings == null || !Accepts(bindings))
            {
                throw new ArgumentException("The collider object does not provide the shape of this handle.",
                    nameof(colliderObject));
            }

            colliderObject.Connect(this);
            _connectedOnce = true;
            _ownsObject = owned;
            ColliderObject = colliderObject;
            _bindings = bindings;
            if (!_pendingLayers.HasValue) AppliedLayers = ObjectLayers;
            Bind(bindings);
            Space.MapCollider(colliderObject, this);
            colliderObject.Disposed += DisconnectObject;
        }

        // Accepts the bindings of an object that provides every value of this handle type.
        internal virtual bool Accepts(ColliderBindings bindings) => true;
        internal virtual void Bind(ColliderBindings bindings) { }

        internal ColliderValue<T> AddValue<T>()
        {
            var value = new ColliderValue<T>();
            _values.Add(value);
            return value;
        }

        internal T ReadValue<T>(ColliderValue<T> value)
        {
            ThrowIfInvalid();
            if (value.IsReserved) return value.Reserved;

            var binding = value.Binding ?? throw NotConnected();
            return ReadBinding(binding.Read);
        }

        internal void WriteValue<T>(ColliderValue<T> value, T next)
        {
            var binding = value.Binding;
            if (binding == null)
            {
                value.Reserve(next);
                return;
            }

            value.Clear();
            WriteBinding(() => binding.Write(next));
        }

        private T ReadConnected<T>(Func<ColliderBindings, T> read)
        {
            var bindings = _bindings ?? throw NotConnected();
            return ReadBinding(() => read(bindings));
        }

        private static InvalidOperationException NotConnected() =>
            new("The value follows a collider object that is not connected.");

        protected override bool CheckValidity()
        {
            var colliderObject = ColliderObject;
            if (colliderObject != null && !colliderObject.IsValid) DisconnectObject();
            return true;
        }

        // Ends the connection after its object was lost; the handle stays usable.
        internal void DisconnectObject()
        {
            using var scope = SpatialDispatch.Enter();
            var errors = new List<Exception>();
            if (!DetachObject(errors)) return;
            SpatialDispatch.Complete(errors);
            NotifyDisconnected();
        }

        // A failed binding belongs to the collider object: exclude the object and keep the handle.
        internal override void FailBinding(Exception exception)
        {
            if (ColliderObject == null || SpatialDispatch.IsPropagating(exception))
            {
                Fail(exception);
                return;
            }

            using var scope = SpatialDispatch.Enter();
            var errors = new List<Exception>();
            DetachObject(errors);
            SpatialDispatch.Report(exception);
            SpatialDispatch.Complete(errors);
            NotifyDisconnected();
        }

        private bool DetachObject(List<Exception> errors)
        {
            var colliderObject = ColliderObject;
            if (colliderObject == null || IsDisposed) return false;
            ClearConnection(colliderObject);

            // Relations end on the next update, as for a deactivated collider.
            Active = false;
            ActiveRevision++;
            SpatialDispatch.Run(colliderObject.Disconnect, errors);
            if (_ownsObject) SpatialDispatch.Run(colliderObject.Dispose, errors);
            SpatialDispatch.Run(() => Space.ReleaseBoundary(this), errors);
            return true;
        }

        private void NotifyDisconnected() =>
            SpatialDispatch.Invoke(_callbacks?.Disconnected, () => IsValid, (_, exception) => Fail(exception));

        private void ClearConnection(IColliderObject<TPosition> colliderObject)
        {
            colliderObject.Disposed -= DisconnectObject;
            Space.UnmapCollider(colliderObject, this);
            ColliderObject = null;
            _bindings = null;
            foreach (var value in _values) value.Unbind();
        }

        // Query
        public CollisionView<TPosition> Filtered(uint layers = uint.MaxValue, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            return new CollisionView<TPosition>(this, layers, masks);
        }

        internal bool Allows(ColliderHandle<TPosition> other) =>
            SpatialFilter.Allows(AppliedLayers, AppliedMasks, other.AppliedLayers, other.AppliedMasks);

        // Update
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
            if (_bindings == null) return;

            TryRunBinding(() =>
            {
                var bindings = _bindings;
                if (bindings == null) return;

                foreach (var value in _values) value.Apply();
                if (_initialFilter || _nextLayers.HasValue || _nextMasks.HasValue)
                {
                    AppliedLayers = _nextLayers ?? ObjectLayers;
                    AppliedMasks = _nextMasks ?? AppliedMasks;
                    bindings.SetFilter(AppliedLayers, AppliedMasks);
                    _initialFilter = false;
                    if (_filterRequest == _frozenFilterRequest) _pendingLayers = _pendingMasks = null;
                }
                if (_nextEnabled.HasValue)
                {
                    bindings.Enabled.Write(_nextEnabled.Value);
                    if (_enabledRequest == _frozenEnabledRequest) _pendingEnabled = null;
                }
                if (_nextTrigger.HasValue)
                {
                    bindings.IsTrigger.Write(_nextTrigger.Value);
                    if (_triggerRequest == _frozenTriggerRequest) _pendingTrigger = null;
                }
            });
        }

        // Leaves later changes of the filter to the next update.
        internal void ApplyInitialFilter()
        {
            if (_bindings == null) return;

            TryRunBinding(() => _bindings?.SetFilter(AppliedLayers, AppliedMasks));
        }

        internal void Prepare()
        {
            if (_bindings == null) return;

            TryRunBinding(() =>
            {
                var bindings = _bindings;
                if (bindings == null) return;

                bindings.Prepare?.Invoke();
                if (IsDisposed || _bindings == null) return;
                var active = bindings.Enabled.Read() && (bindings.IsActive?.Invoke() ?? true);
                var trigger = bindings.IsTrigger.Read();

                // The first observation only learns how the object was created.
                if (_prepared && active != Active) ActiveRevision++;
                if (_prepared && trigger != AppliedTrigger) TriggerRevision++;
                _prepared = true;
                Active = active;
                AppliedTrigger = trigger;
                AppliedLayers = ObjectLayers;
            });
        }

        // Notification
        internal void InvalidateCollisions() => _collisions = null;

        private IReadOnlyList<CollisionInfo<TPosition>> BuildCollisions()
        {
            var groups = new Dictionary<object, List<Contact<TPosition>>>(SpatialSubjectComparer.Instance);
            foreach (var entry in Relations)
            {
                var other = entry.Key.Other;
                if (!groups.TryGetValue(other.Subject, out var contacts))
                    groups.Add(other.Subject, contacts = new List<Contact<TPosition>>());
                contacts.Add(new Contact<TPosition>(other, other.AppliedLayers, other.AppliedMasks,
                    entry.Key.Trigger, entry.Value.PointsFor(this)));
            }
            var infos = new List<CollisionInfo<TPosition>>(groups.Count);
            foreach (var group in groups) infos.Add(new CollisionInfo<TPosition>(group.Key, group.Value));
            return infos.AsReadOnly();
        }

        internal CollisionInfo<TPosition> Info(object subject, bool trigger)
        {
            foreach (var info in CurrentCollisions)
            {
                if (!ReferenceEquals(info.Subject, subject)) continue;
                var contacts = new List<Contact<TPosition>>();
                foreach (var contact in info.Contacts)
                    if (contact.IsTrigger == trigger) contacts.Add(contact);
                return contacts.Count == 0 ? null : new CollisionInfo<TPosition>(subject, contacts);
            }
            return null;
        }

        internal void Publish(CollisionInfo<TPosition> info, bool trigger, CollisionPhase phase)
        {
            if (info == null || !IsValid) return;
            if (phase == CollisionPhase.Enter) (trigger ? _enteredTrigger : _enteredCollision).Add(info.Subject);
            bool Active()
            {
                if (!IsValid || !Space.IsValid) return false;
                foreach (var contact in info.Contacts) if (!contact.Handle.IsValid) return false;
                return true;
            }
            SpatialDispatch.Invoke(_callbacks?.Select(trigger, phase), info, Active,
                (_, exception) => Fail(exception, Space.FindHandles(info.Contacts)));
        }

        internal void PublishStays()
        {
            if (Relations.Count == 0 || !IsValid) return;
            if (_callbacks?.CollisionStay == null && _callbacks?.TriggerStay == null) return;

            foreach (var info in CurrentCollisions)
            {
                if (!IsValid) return;
                if (!_enteredCollision.Contains(info.Subject)) Publish(Info(info.Subject, false), false,
                    CollisionPhase.Stay);
                if (!_enteredTrigger.Contains(info.Subject)) Publish(Info(info.Subject, true), true,
                    CollisionPhase.Stay);
            }
        }

        // Disposal
        protected override void OnDispose()
        {
            _callbacks = null;
            CreateObject = null;
            Space.Unregister(this);
            var colliderObject = ColliderObject;
            if (colliderObject != null) ClearConnection(colliderObject);
            _collisions = Array.Empty<CollisionInfo<TPosition>>();
            _enteredCollision.Clear();
            _enteredTrigger.Clear();
            if (colliderObject == null) return;

            // An object connected from outside stays with its creator.
            try { colliderObject.Disconnect(); }
            finally { if (_ownsObject) colliderObject.Dispose(); }
        }
    }

    internal sealed class CollisionRelation<TPosition>
    {
        public CollisionNotification<TPosition> Start { get; }
        public bool Ended { get; set; }
        private IReadOnlyList<ContactPoint<TPosition>> _points;
        private IReadOnlyList<ContactPoint<TPosition>> _reversed;

        public CollisionRelation(CollisionNotification<TPosition> start)
        {
            Start = start;
            SetPoints(start.ContactPoints);
        }

        public void SetPoints(IReadOnlyList<ContactPoint<TPosition>> points)
        {
            _points = points;
            var reversed = new List<ContactPoint<TPosition>>(points.Count);
            foreach (var point in points) reversed.Add(point.Reversed());
            _reversed = reversed.AsReadOnly();
        }

        public IReadOnlyList<ContactPoint<TPosition>> PointsFor(ColliderHandle<TPosition> owner) =>
            ReferenceEquals(Start.Pair.First, owner) ? _points : _reversed;
    }
}
