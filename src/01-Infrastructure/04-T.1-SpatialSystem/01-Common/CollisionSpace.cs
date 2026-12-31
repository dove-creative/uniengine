using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public partial class CollisionSpace<TPosition> : SpatialSpace, ICollisionSpace<TPosition>
    {
        // Front
        public ICollisionAgency<TPosition> Agency { get; private set; }
        public bool IsConnected => IsValid && Agency != null;
        public QueryManager<TPosition> QueryManager { get; }
        internal bool IsUpdating => _updating;

        // Control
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
        private readonly List<ColliderHandle<TPosition>> _unfilteredObjects = new();
        private readonly Queue<CollisionNotification<TPosition>> _notifications = new();
        private Action _disconnected;


        // Content --------------------
        // Construction
        public CollisionSpace() : base(() => true) => QueryManager = new QueryManager<TPosition>(this);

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
            agency.Connect(this);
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
            SpatialDispatch.Run(agency.Disconnect, errors);
            foreach (ColliderHandle<TPosition> handle in SnapshotHandles())
                SpatialDispatch.Run(handle.DisconnectObject, errors);
            DisconnectBodies(errors);
            SpatialDispatch.Complete(errors);
            SpatialDispatch.Invoke(_disconnected, () => IsValid, (handler, exception) =>
            {
                _disconnected -= handler;
                SpatialDispatch.Report(exception);
            });
        }

        // Colliders
        public ColliderHandle<TPosition> BindCollider(IColliderObject<TPosition> colliderObject, object subject,
            ColliderCallbacks<TPosition> callbacks = null, uint? layers = null, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(colliderObject, nameof(colliderObject));
            SpatialValidation.Required(subject, nameof(subject));
            if (Agency == null || !ReferenceEquals(Agency, colliderObject.Agency))
                throw new ArgumentException("The collider object belongs to another agency.", nameof(colliderObject));
            if (!colliderObject.IsValid) throw new ObjectDisposedException(nameof(colliderObject));
            if (colliderObject.Handle != null)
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
            ColliderCallbacks<TPosition> callbacks, uint? layers, uint masks) =>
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
            CreateReservedBodies();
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

        // A physical space keeps rigidbodies beside its colliders.
        private protected virtual void CreateReservedBodies() { }
        private protected virtual void ApplyBodySettings() { }
        private protected virtual void DisconnectBodies(List<Exception> errors) { }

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
                if (colliderObject.Handle == null) colliderObject.Dispose();
                if (exception is ArgumentException)
                    throw new InvalidOperationException("The agency created the wrong collider shape.", exception);
                throw;
            }
        }

        internal void MapCollider(IColliderObject<TPosition> colliderObject, ColliderHandle<TPosition> handle)
        {
            _colliderMap.Add(colliderObject, handle);
            _unfilteredObjects.Add(handle);
        }

        internal void UnmapCollider(IColliderObject<TPosition> colliderObject, ColliderHandle<TPosition> handle)
        {
            if (_colliderMap.TryGetValue(colliderObject, out var mapped) && ReferenceEquals(mapped, handle))
                _colliderMap.Remove(colliderObject);
            _unfilteredObjects.Remove(handle);
        }

        // Gives the engine the filters colliders were created with, for a query before their first update.
        private protected void ApplyInitialFilters()
        {
            if (_unfilteredObjects.Count == 0) return;

            var handles = _unfilteredObjects.ToArray();
            _unfilteredObjects.Clear();
            foreach (var handle in handles) handle.ApplyInitialFilter();
        }

        // Update
        public void Update(float deltaTime)
        {
            using var scope = SpatialDispatch.Enter();
            ThrowIfInvalid();
            SpatialValidation.Positive(deltaTime, nameof(deltaTime));
            Process(() => Agency.Advance(deltaTime));
        }

        // Applies settings, lets the engine observe the world and delivers what it observed.
        private protected void Process(Action advance)
        {
            using var scope = SpatialDispatch.Enter();
            ThrowIfInvalid();
            if (_updating || QueryManager.IsUpdating)
                throw new InvalidOperationException("A world update cannot be nested.");
            _updating = true;
            try
            {
                if (Agency != null) CreateReservedObjects();
                var handles = SnapshotHandles();
                foreach (ColliderHandle<TPosition> handle in handles) handle.FreezeSettings();
                ApplyBodySettings();
                foreach (ColliderHandle<TPosition> handle in handles) handle.ApplySettings();
                _unfilteredObjects.Clear();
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
                if (!IsValid || (Agency != null && !TryAdvance(advance))) return;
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
                    handle.InvalidateCollisions();
                    handle.PublishStays();
                }
            }
            finally { _updating = false; }
        }

        private bool TryAdvance(Action advance)
        {
            try { advance(); return true; }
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

            hits.Sort(CompareHits);
            return hits.AsReadOnly();
        }

        private static int CompareHits(SpatialRaycastHit<TPosition> left, SpatialRaycastHit<TPosition> right)
        {
            var distance = left.Distance.CompareTo(right.Distance);
            return distance != 0 ? distance : CompareColliders(left.Collider, right.Collider);
        }

        // Colliders at the same Z keep the order their handles were created in.
        private static int CompareColliders(ColliderHandle<TPosition> left, ColliderHandle<TPosition> right)
        {
            var z = left.QueryZ.CompareTo(right.QueryZ);
            return z != 0 ? z : left.Order.CompareTo(right.Order);
        }

        // Finds the colliders that contain the point, from the smallest Z.
        public IReadOnlyList<ColliderHandle<TPosition>> OverlapPoint(
            TPosition point, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialVector<TPosition>.Validate(point, nameof(point));
            if (_bindings == null) return NoColliders;

            var query = filter ?? SpatialQueryFilter.Default;
            var result = new List<ColliderHandle<TPosition>>(
                CopyColliders(_bindings.OverlapPoint(point, query), query));
            result.Sort(CompareColliders);
            return result.AsReadOnly();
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
            first.Relations.TryGetValue((second, trigger), out var current);
            if (notification.IsEntering)
            {
                if (!notification.Holds || current != null) return;
            }
            else if (current == null || current.Start.RelationshipId != notification.RelationshipId) return;

            if (notification.Phase == CollisionPhase.Stay)
            {
                UpdatePoints(current, notification);
                return;
            }

            // Both colliders hold the change before either of them is told about it.
            var firstBefore = first.Info(second.Subject, trigger);
            var secondBefore = second.Info(first.Subject, trigger);
            if (notification.IsEntering)
            {
                current = new CollisionRelation<TPosition>(notification);
                first.Relations.Add((second, trigger), current);
                second.Relations.Add((first, trigger), current);
            }
            else
            {
                first.Relations.Remove((second, trigger));
                second.Relations.Remove((first, trigger));
            }

            first.InvalidateCollisions();
            second.InvalidateCollisions();
            var firstAfter = first.Info(second.Subject, trigger);
            var secondAfter = second.Info(first.Subject, trigger);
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

        private static void UpdatePoints(
            CollisionRelation<TPosition> relation, CollisionNotification<TPosition> notification)
        {
            if (relation.Ended || !relation.Start.Holds) return;

            var first = notification.Pair.First;
            if (ReferenceEquals(relation.Start.Pair.First, first)) relation.SetPoints(notification.ContactPoints);
            else
            {
                var reversed = new List<ContactPoint<TPosition>>();
                foreach (var point in notification.ContactPoints) reversed.Add(point.Reversed());
                relation.SetPoints(reversed.AsReadOnly());
            }

            first.InvalidateCollisions();
            notification.Pair.Second.InvalidateCollisions();
        }

        // Finds the registered handles that the contacts expose only through the reading contract.
        internal SpatialHandle[] FindHandles(IReadOnlyList<Contact<TPosition>> contacts)
        {
            var handles = SnapshotHandles();
            var found = new List<SpatialHandle>(contacts.Count);
            foreach (var contact in contacts)
            {
                var handle = Array.Find(handles, value => ReferenceEquals(value, contact.Handle));
                if (handle != null) found.Add(handle);
            }

            return found.ToArray();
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
                other.InvalidateCollisions();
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
            QueryManager.DisposeAll();
            _walls = null;
            Bounds = null;
            var agency = Agency;
            Agency = null;
            _bindings = null;
            _colliderMap.Clear();
            _reservedObjects.Clear();
            _unfilteredObjects.Clear();
            var unsubscribe = _unsubscribe;
            _unsubscribe = null;
            _notifications.Clear();
            _disconnected = null;
            if (agency == null) return;

            // The agency only learns that the connection ended; it stays with its creator.
            agency.Disposed -= DisconnectAgency;
            agency.RequestedBoundsChanged -= ApplyRequestedBounds;
            try { unsubscribe?.Invoke(); }
            finally { agency.Disconnect(); }
        }
    }
}
