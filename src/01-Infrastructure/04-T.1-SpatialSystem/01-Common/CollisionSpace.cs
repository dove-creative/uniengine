using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public partial class CollisionSpace<TPosition> : SpatialSpace
    {
        // Front
        public ICollisionAgency<TPosition> Agency { get; private set; }
        public bool IsConnected => IsValid && Agency != null;
        public RayManager<TPosition> RayManager { get; }
        public bool SupportsScreenRays => typeof(TPosition) == typeof(Vector3) || Agency is IScreenRayAgency<TPosition>;
        internal bool IsUpdating => _updating;

        // Control
        public event Action<CollisionPair<TPosition>> CollisionEnter
        {
            add { ThrowIfInvalid(); _collisionEnter += value; }
            remove => _collisionEnter -= value;
        }
        public event Action<CollisionPair<TPosition>> CollisionExit
        {
            add { ThrowIfInvalid(); _collisionExit += value; }
            remove => _collisionExit -= value;
        }
        public event Action<CollisionPair<TPosition>> TriggerEnter
        {
            add { ThrowIfInvalid(); _triggerEnter += value; }
            remove => _triggerEnter -= value;
        }
        public event Action<CollisionPair<TPosition>> TriggerExit
        {
            add { ThrowIfInvalid(); _triggerExit += value; }
            remove => _triggerExit -= value;
        }
        public event Action Disconnected
        {
            add { ThrowIfInvalid(); _disconnected += value; }
            remove => _disconnected -= value;
        }

        // Internal
        private CollisionAgencyBindings<TPosition> _bindings;
        private Action _unsubscribe;
        private bool _connectedOnce;
        private bool _updating;
        private readonly Dictionary<IColliderObject<TPosition>, ColliderHandle<TPosition>> _colliderMap = new();
        private readonly List<ColliderHandle<TPosition>> _reservedObjects = new();
        private readonly Queue<CollisionNotification<TPosition>> _notifications = new();
        private Action<CollisionPair<TPosition>> _collisionEnter;
        private Action<CollisionPair<TPosition>> _collisionExit;
        private Action<CollisionPair<TPosition>> _triggerEnter;
        private Action<CollisionPair<TPosition>> _triggerExit;
        private Action _disconnected;


        // Content --------------------
        // Construction
        public CollisionSpace() : base(() => true) => RayManager = new RayManager<TPosition>(this);

        // Connection
        public void Connect(ICollisionAgency<TPosition> agency)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(agency, nameof(agency));
            if (_connectedOnce) throw new InvalidOperationException("A space can be connected to only one agency.");
            ValidateAgency(agency);
            if (!agency.IsValid) throw new ObjectDisposedException(nameof(agency));

            var bindings = agency.Bindings
                ?? throw new ArgumentException("The agency must provide bindings.", nameof(agency));
            var request = agency.RequestedBounds;
            if (request?.Mode == SpatialBoundsMode.Physical) RequirePhysicalBounds(request.Value.Bounds.Value);

            // The agency accepts one space before this space replaces any engine subscription.
            agency.Connect();
            Agency = agency;
            _bindings = bindings;
            try
            {
                _unsubscribe = bindings.Subscribe(Receive)
                    ?? throw new InvalidOperationException("Subscription must return a disconnect action.");
                agency.Disposed += DisconnectAgency;
                agency.RequestedBoundsChanged += ApplyRequestedBounds;
            }
            catch
            {
                // Leave both sides unconnected so that either can still connect again.
                var unsubscribe = _unsubscribe;
                _unsubscribe = null;
                Agency = null;
                _bindings = null;
                try
                {
                    agency.Disposed -= DisconnectAgency;
                    agency.RequestedBoundsChanged -= ApplyRequestedBounds;
                    unsubscribe?.Invoke();
                }
                finally { agency.CancelConnection(); }
                throw;
            }
            _connectedOnce = true;

            // Reserve the requested walls first so that every reserved object is created on the same path.
            if (request.HasValue) ApplyBounds(request.Value.Bounds, request.Value.Mode, false);
            CreateReservedObjects();
        }

        protected virtual void ValidateAgency(ICollisionAgency<TPosition> agency) { }

        protected override bool CheckValidity()
        {
            var agency = Agency;
            if (agency != null && !agency.IsValid) DisconnectAgency();
            return true;
        }

        // Ends the connection after the agency was lost; the space stays usable without it.
        private void DisconnectAgency()
        {
            var agency = Agency;
            if (agency == null || IsDisposed) return;

            using var scope = SpatialDispatch.Enter();
            var unsubscribe = _unsubscribe;
            _unsubscribe = null;
            Agency = null;
            _bindings = null;
            _notifications.Clear();
            var errors = new List<Exception>();
            SpatialDispatch.Run(() => agency.Disposed -= DisconnectAgency, errors);
            SpatialDispatch.Run(() => agency.RequestedBoundsChanged -= ApplyRequestedBounds, errors);
            SpatialDispatch.Run(unsubscribe, errors);
            foreach (ColliderHandle<TPosition> handle in SnapshotHandles())
                SpatialDispatch.Run(handle.DisconnectObject, errors);
            SpatialDispatch.Complete(errors);
            SpatialDispatch.Invoke(_disconnected, () => IsValid, (handler, exception) =>
            {
                _disconnected -= handler;
                SpatialDispatch.Report(exception);
            });
        }

        // Colliders
        public ColliderHandle<TPosition> BindCollider(IColliderObject<TPosition> colliderObject, object subject,
            ColliderCallbacks<TPosition> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(colliderObject, nameof(colliderObject));
            SpatialValidation.Required(subject, nameof(subject));
            if (Agency == null || !ReferenceEquals(Agency, colliderObject.Agency))
                throw new ArgumentException("The collider object belongs to another agency.", nameof(colliderObject));
            if (!colliderObject.IsValid) throw new ObjectDisposedException(nameof(colliderObject));
            if (colliderObject.IsConnected)
                throw new InvalidOperationException("The collider object is already connected.");

            var handle = CreateHandle(colliderObject.Bindings, subject, callbacks, layers, masks);
            try { handle.Connect(colliderObject); }
            catch
            {
                handle.Discard();
                throw;
            }

            return handle;
        }

        // Creates the handle type that matches the shape the bindings provide.
        protected virtual ColliderHandle<TPosition> CreateHandle(ColliderBindings bindings, object subject,
            ColliderCallbacks<TPosition> callbacks, uint layers, uint masks) =>
            new(this, subject, callbacks, layers, masks);

        public ColliderHandle<TPosition> FindCollider(IColliderObject<TPosition> colliderObject)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(colliderObject, nameof(colliderObject));
            return _colliderMap.TryGetValue(colliderObject, out var handle) && handle.IsConnected ? handle : null;
        }

        // Reserves an object the space creates for the handle, now if connected or else on connection.
        protected T CreateCollider<T>(T handle, Func<T, IColliderObject<TPosition>> create)
            where T : ColliderHandle<TPosition>
        {
            handle.CreateObject = () => create(handle);
            _reservedObjects.Add(handle);
            if (Agency == null) return handle;

            try { CreateObject(handle); }
            catch
            {
                handle.Discard();
                throw;
            }

            return handle;
        }

        private void CreateReservedObjects()
        {
            if (_reservedObjects.Count == 0) return;

            foreach (var handle in _reservedObjects.ToArray())
            {
                if (Agency == null) return;
                if (handle.IsDisposed || handle.CreateObject == null)
                {
                    _reservedObjects.Remove(handle);
                    continue;
                }

                try { CreateObject(handle); }
                catch (Exception exception) when (!SpatialDispatch.IsPropagating(exception)) { handle.Fail(exception); }
            }
        }

        private void CreateObject(ColliderHandle<TPosition> handle)
        {
            var create = handle.CreateObject;
            handle.CreateObject = null;
            _reservedObjects.Remove(handle);
            var colliderObject = create();
            if (colliderObject == null || !ReferenceEquals(colliderObject.Agency, Agency))
                throw new InvalidOperationException("The agency created a missing or foreign collider object.");

            try { handle.Attach(colliderObject, true); }
            catch (Exception exception)
            {
                if (!colliderObject.IsConnected) colliderObject.Dispose();
                if (exception is ArgumentException)
                    throw new InvalidOperationException("The agency created the wrong collider shape.", exception);
                throw;
            }
        }

        internal void MapCollider(IColliderObject<TPosition> colliderObject, ColliderHandle<TPosition> handle) =>
            _colliderMap.Add(colliderObject, handle);

        internal void UnmapCollider(IColliderObject<TPosition> colliderObject, ColliderHandle<TPosition> handle)
        {
            if (_colliderMap.TryGetValue(colliderObject, out var mapped) && ReferenceEquals(mapped, handle))
                _colliderMap.Remove(colliderObject);
        }

        // Update
        public void Update(float deltaTime)
        {
            using var scope = SpatialDispatch.Enter();
            ThrowIfInvalid();
            SpatialValidation.Positive(deltaTime, nameof(deltaTime));
            if (_updating || RayManager.IsUpdating)
                throw new InvalidOperationException("A world update cannot be nested.");
            _updating = true;
            try
            {
                if (Agency != null) CreateReservedObjects();
                var handles = SnapshotHandles();
                foreach (ColliderHandle<TPosition> handle in handles) handle.FreezeSettings();
                foreach (ColliderHandle<TPosition> handle in handles) handle.ApplySettings();
                foreach (ColliderHandle<TPosition> handle in handles) handle.Prepare();
                if (!IsValid) return;
                var exits = ReconcileRelations(handles);
                // Preserve invalidation even if advancing the native world interrupts this update.
                var pendingCount = _notifications.Count;
                for (var index = 0; index < pendingCount; index++)
                {
                    var pending = _notifications.Dequeue();
                    if (pending.Pair.First == null || pending.Phase == CollisionPhase.Exit || pending.Holds)
                        _notifications.Enqueue(pending);
                }
                if (!IsValid || (Agency != null && !TryAdvance(deltaTime))) return;
                var count = _notifications.Count;
                foreach (var exit in exits)
                {
                    if (!IsValid) return;
                    Dispatch(exit);
                }
                for (var index = 0; IsValid && index < count && _notifications.Count != 0; index++)
                    Dispatch(_notifications.Dequeue());
                foreach (ColliderHandle<TPosition> handle in SnapshotHandles())
                {
                    if (!IsValid) return;
                    handle.RebuildCollisions();
                    handle.PublishStays();
                }
            }
            finally { _updating = false; }
        }

        private bool TryAdvance(float deltaTime)
        {
            try { Agency.Advance(deltaTime); return true; }
            catch (SpatialEngineException) { throw; }
            catch (Exception exception) when (!SpatialDispatch.IsPropagating(exception))
            {
                SpatialDispatch.Report(exception);
                return false;
            }
        }

        public bool Raycast(
            TPosition origin, TPosition direction, out SpatialRaycastHit<TPosition> hit,
            float maxDistance = float.PositiveInfinity, SpatialQueryFilter? filter = null)
        {
            var hits = RaycastAll(origin, direction, maxDistance, filter);
            hit = hits.Count == 0 ? default : hits[0];
            return hits.Count != 0;
        }

        public IReadOnlyList<SpatialRaycastHit<TPosition>> RaycastAll(
            TPosition origin, TPosition direction,
            float maxDistance = float.PositiveInfinity, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialVector<TPosition>.Validate(origin, nameof(origin));
            SpatialVector<TPosition>.Validate(direction, nameof(direction));
            SpatialValidation.Distance(maxDistance, nameof(maxDistance));
            var normalized = SpatialVector<TPosition>.Direction(direction, nameof(direction));
            if (_bindings == null) return Array.Empty<SpatialRaycastHit<TPosition>>();

            var query = filter ?? SpatialQueryFilter.Default;
            return ResolveHits(_bindings.RaycastAll(origin, normalized, maxDistance, query), query);
        }

        public IReadOnlyList<SpatialRaycastHit<TPosition>> RaycastScreen(
            ScreenRayProjection projection, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            if (typeof(TPosition) == typeof(Vector3))
                return RaycastAll(SpatialVector<TPosition>.FromVector3(projection.Origin),
                    SpatialVector<TPosition>.FromVector3(projection.Direction), projection.MaxDistance, filter);
            if (Agency == null) return Array.Empty<SpatialRaycastHit<TPosition>>();
            if (!(Agency is IScreenRayAgency<TPosition> screen))
                throw new NotSupportedException("This agency does not support projected screen rays.");
            if (projection.Direction == Vector3.Zero)
                throw new ArgumentException("Missing ray direction.", nameof(projection));
            var query = filter ?? SpatialQueryFilter.Default;
            return ResolveHits(screen.RaycastScreen(projection, query), query);
        }

        private IReadOnlyList<SpatialRaycastHit<TPosition>> ResolveHits(
            IReadOnlyList<AgencyRaycastHit<TPosition>> source, SpatialQueryFilter filter)
        {
            if (source == null) throw new InvalidOperationException("The backend returned no raycast collection.");
            var hits = new List<SpatialRaycastHit<TPosition>>(source.Count);

            foreach (var hit in source)
            {
                var collider = Resolve(hit.Collider, filter);
                if (collider != null)
                    hits.Add(new SpatialRaycastHit<TPosition>(collider, hit.Point, hit.Normal, hit.Distance));
            }

            hits.Sort((left, right) => left.Distance.CompareTo(right.Distance));
            return hits.AsReadOnly();
        }

        private ColliderHandle<TPosition> Resolve(IColliderObject<TPosition> colliderObject, SpatialQueryFilter filter)
        {
            if (colliderObject == null || !ReferenceEquals(colliderObject.Agency, Agency))
                throw new InvalidOperationException("The agency returned a foreign or missing collider object.");
            if (!_colliderMap.TryGetValue(colliderObject, out var handle) || handle.IsBoundary || !handle.IsConnected)
                return null;
            return (handle.AppliedLayers & filter.LayerMask) != 0 && (filter.IncludeTriggers || !handle.IsTrigger)
                ? handle : null;
        }

        protected static IReadOnlyList<ColliderHandle<TPosition>> NoColliders { get; } =
            Array.Empty<ColliderHandle<TPosition>>();

        protected IReadOnlyList<ColliderHandle<TPosition>> CopyColliders(
            IReadOnlyList<IColliderObject<TPosition>> source, SpatialQueryFilter filter)
        {
            if (source == null) throw new InvalidOperationException("The agency returned no overlap collection.");
            var seen = new HashSet<ColliderHandle<TPosition>>();
            var result = new List<ColliderHandle<TPosition>>();
            foreach (var colliderObject in source)
            {
                var handle = Resolve(colliderObject, filter);
                if (handle != null && seen.Add(handle)) result.Add(handle);
            }
            return result.AsReadOnly();
        }

        private void Receive(AgencyCollisionNotification<TPosition> notification)
        {
            if (IsDisposed || Agency == null) return;
            if (notification.First == null || notification.Second == null
                || !ReferenceEquals(notification.First.Agency, Agency)
                || !ReferenceEquals(notification.Second.Agency, Agency))
            {
                _notifications.Enqueue(default);
                return;
            }
            if (!_colliderMap.TryGetValue(notification.First, out var first)
                || !_colliderMap.TryGetValue(notification.Second, out var second)) return;
            if (first.IsBoundary && second.IsBoundary) return;
            _notifications.Enqueue(new CollisionNotification<TPosition>(new CollisionPair<TPosition>(first, second),
                notification.IsTrigger, notification.Phase, notification.RelationshipId, notification.ContactPoints));
        }

        private static List<CollisionNotification<TPosition>> ReconcileRelations(SpatialHandle[] handles)
        {
            var exits = new List<CollisionNotification<TPosition>>();
            foreach (ColliderHandle<TPosition> handle in handles)
            {
                foreach (var relation in handle.Relations.Values)
                {
                    var start = relation.Start;
                    if (!ReferenceEquals(start.Pair.First, handle)) continue;
                    relation.Ended |= !start.Holds;
                    if (relation.Ended) exits.Add(new CollisionNotification<TPosition>(
                        start.Pair, start.IsTrigger, CollisionPhase.Exit, start.RelationshipId));
                }
            }
            return exits;
        }

        private void Dispatch(CollisionNotification<TPosition> notification)
        {
            var first = notification.Pair.First;
            var second = notification.Pair.Second;
            if (first == null || second == null || !ReferenceEquals(first.Space, this)
                || !ReferenceEquals(second.Space, this) || notification.RelationshipId <= 0)
            {
                SpatialDispatch.Report(new InvalidOperationException("The backend supplied an invalid relationship."));
                return;
            }
            if (!first.IsValid || !second.IsValid) return;
            var trigger = notification.IsTrigger;
            var firstBefore = first.Info(second.Subject, trigger);
            var secondBefore = second.Info(first.Subject, trigger);
            first.Relations.TryGetValue((second, trigger), out var current);
            if (notification.Phase == CollisionPhase.Enter)
            {
                if (!notification.Holds || current != null) return;
                current = new CollisionRelation<TPosition>(notification);
                first.Relations.Add((second, trigger), current);
                second.Relations.Add((first, trigger), current);
            }
            else
            {
                if (current == null || current.Start.RelationshipId != notification.RelationshipId) return;
                if (notification.Phase == CollisionPhase.Stay)
                {
                    if (current.Ended || !current.Start.Holds) return;
                    if (ReferenceEquals(current.Start.Pair.First, first)) current.SetPoints(notification.ContactPoints);
                    else
                    {
                        var reversed = new List<ContactPoint<TPosition>>();
                        foreach (var point in notification.ContactPoints) reversed.Add(point.Reversed());
                        current.SetPoints(reversed.AsReadOnly());
                    }
                }
                else
                {
                    first.Relations.Remove((second, trigger));
                    second.Relations.Remove((first, trigger));
                }
            }
            first.RebuildCollisions();
            second.RebuildCollisions();
            if (notification.Phase == CollisionPhase.Stay) return;
            var firstAfter = first.Info(second.Subject, trigger);
            var secondAfter = second.Info(first.Subject, trigger);
            var handlers = trigger
                ? (notification.IsEntering ? _triggerEnter : _triggerExit)
                : (notification.IsEntering ? _collisionEnter : _collisionExit);
            SpatialDispatch.Invoke(handlers, notification.Pair,
                () => IsValid && first.IsValid && second.IsValid,
                (handler, exception) => { Unsubscribe(notification, handler); SpatialDispatch.Report(exception); });
            if (notification.IsEntering)
            {
                if (firstBefore == null) first.Publish(firstAfter, trigger, CollisionPhase.Enter);
                if (secondBefore == null) second.Publish(secondAfter, trigger, CollisionPhase.Enter);
            }
            else
            {
                if (firstAfter == null) first.Publish(firstBefore, trigger, CollisionPhase.Exit);
                if (secondAfter == null) second.Publish(secondBefore, trigger, CollisionPhase.Exit);
            }
        }

        private void Unsubscribe(CollisionNotification<TPosition> notification,
            Action<CollisionPair<TPosition>> handler)
        {
            if (notification.IsTrigger)
            {
                if (notification.IsEntering) _triggerEnter -= handler;
                else _triggerExit -= handler;
            }
            else
            {
                if (notification.IsEntering) _collisionEnter -= handler;
                else _collisionExit -= handler;
            }
        }

        protected override void RemoveRelations(SpatialHandle value)
        {
            var handle = (ColliderHandle<TPosition>)value;
            if (handle.ColliderObject != null) UnmapCollider(handle.ColliderObject, handle);
            _reservedObjects.Remove(handle);
            foreach (var entry in handle.Relations)
            {
                var other = entry.Key.Other;
                other.Relations.Remove((handle, entry.Key.Trigger));
                other.RebuildCollisions();
            }
            handle.Relations.Clear();
            ReleaseBoundary(handle);
        }

        // A lost wall breaks the enclosure, so the bounds fall back to logical ones.
        internal void ReleaseBoundary(ColliderHandle<TPosition> handle)
        {
            if (!IsDisposed && handle.IsBoundary && _walls != null && _walls.Contains(handle))
                ReplaceBounds(Bounds, null);
        }

        protected override void OnDispose()
        {
            RayManager.DetachAll();
            _walls = null;
            Bounds = null;
            var agency = Agency;
            Agency = null;
            _bindings = null;
            _colliderMap.Clear();
            _reservedObjects.Clear();
            var unsubscribe = _unsubscribe;
            _unsubscribe = null;
            _notifications.Clear();
            _collisionEnter = null;
            _collisionExit = null;
            _triggerEnter = null;
            _triggerExit = null;
            _disconnected = null;
            if (agency != null)
            {
                agency.Disposed -= DisconnectAgency;
                agency.RequestedBoundsChanged -= ApplyRequestedBounds;
            }

            unsubscribe?.Invoke();
        }
    }
}
