using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public partial class CollisionSpace<P> : SpatialSpace
    {
        public ICollisionAgency<P> Agency { get; }
        // Control
        public event Action<CollisionPair<P>> CollisionEnter
        {
            add { ThrowIfInvalid(); _collisionEnter += value; }
            remove => _collisionEnter -= value;
        }
        public event Action<CollisionPair<P>> CollisionExit
        {
            add { ThrowIfInvalid(); _collisionExit += value; }
            remove => _collisionExit -= value;
        }
        public event Action<CollisionPair<P>> TriggerEnter
        {
            add { ThrowIfInvalid(); _triggerEnter += value; }
            remove => _triggerEnter -= value;
        }
        public event Action<CollisionPair<P>> TriggerExit
        {
            add { ThrowIfInvalid(); _triggerExit += value; }
            remove => _triggerExit -= value;
        }


        private readonly CollisionAgencyBindings<P> _bindings;
        private Action _unsubscribe;
        private bool _updating;
        private readonly Dictionary<IColliderObject<P>, ColliderHandle<P>> _colliderMap = new();
        private readonly Queue<CollisionNotification<P>> _notifications = new();
        private Action<CollisionPair<P>> _collisionEnter;
        private Action<CollisionPair<P>> _collisionExit;
        private Action<CollisionPair<P>> _triggerEnter;
        private Action<CollisionPair<P>> _triggerExit;


        public CollisionSpace(ICollisionAgency<P> agency)
            : base(() => agency.IsValid, SpatialValidation.Required(agency, nameof(agency)).Dispose)
        {
            if (!agency.IsValid) throw new ObjectDisposedException(nameof(agency));
            Agency = agency;
            _bindings = agency.Bindings;
            agency.Connect();
            try
            {
                _unsubscribe = _bindings.Subscribe(Receive)
                    ?? throw new InvalidOperationException("Subscription must return a disconnect action.");
                agency.Disposed += Dispose;
                if (agency is ICollisionSpaceInitializer<P> initializer) initializer.InitializeSpace(this);
            }
            catch
            {
                // Roll back this connection without disposing the caller's agency.
                try { DisposeWithoutRelease(); }
                finally { agency.CancelConnection(); }
                throw;
            }
        }

        public ColliderHandle<P> BindCollider(IColliderObject<P> colliderObject, object subject,
            ColliderCallbacks<P> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(colliderObject, nameof(colliderObject));
            SpatialValidation.Required(subject, nameof(subject));
            if (!ReferenceEquals(Agency, colliderObject.Agency))
                throw new ArgumentException("The collider object belongs to another agency.", nameof(colliderObject));
            if (!colliderObject.IsValid) throw new ObjectDisposedException(nameof(colliderObject));
            if (colliderObject.Handle != null)
                throw new InvalidOperationException("The collider object is already connected.");
            var handle = colliderObject.CreateHandle(this, subject, callbacks, layers, masks);
            if (handle != null && ReferenceEquals(handle.Space, this)
                && ReferenceEquals(handle.ColliderObject, colliderObject))
            {
                if (ReferenceEquals(colliderObject.Handle, handle) && handle.IsValid) return handle;
                handle.Dispose();
            }
            throw new InvalidOperationException("The collider object created an invalid domain handle.");
        }

        internal void RegisterCollider(ColliderHandle<P> collider, IColliderObject<P> colliderObject)
        {
            _colliderMap.Add(colliderObject, collider);
            Register(collider);
        }

        public void Update(float deltaTime)
        {
            using var scope = SpatialDispatch.Enter();
            ThrowIfInvalid();
            SpatialValidation.Positive(deltaTime, nameof(deltaTime));
            if (_updating) throw new InvalidOperationException("A world update cannot be nested.");
            _updating = true;
            try
            {
                var handles = SnapshotHandles();
                foreach (ColliderHandle<P> handle in handles) handle.FreezeSettings();
                foreach (ColliderHandle<P> handle in handles) handle.ApplySettings();
                foreach (ColliderHandle<P> handle in handles) handle.Prepare();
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
                if (!IsValid || !TryAdvance(deltaTime)) return;
                var count = _notifications.Count;
                foreach (var exit in exits)
                {
                    if (!IsValid) return;
                    Dispatch(exit);
                }
                for (var index = 0; IsValid && index < count && _notifications.Count != 0; index++)
                    Dispatch(_notifications.Dequeue());
                foreach (ColliderHandle<P> handle in SnapshotHandles())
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
            P origin, P direction, out SpatialRaycastHit<P> hit,
            float maxDistance = float.PositiveInfinity, SpatialQueryFilter? filter = null)
        {
            var hits = RaycastAll(origin, direction, maxDistance, filter);
            hit = hits.Count == 0 ? default : hits[0];
            return hits.Count != 0;
        }

        public IReadOnlyList<SpatialRaycastHit<P>> RaycastAll(
            P origin, P direction,
            float maxDistance = float.PositiveInfinity, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialVector<P>.Validate(origin, nameof(origin));
            SpatialVector<P>.Validate(direction, nameof(direction));
            SpatialValidation.Distance(maxDistance, nameof(maxDistance));
            var normalized = SpatialVector<P>.Direction(direction, nameof(direction));

            var source = _bindings.RaycastAll(origin, normalized, maxDistance, filter ?? SpatialQueryFilter.Default)
                ?? throw new InvalidOperationException("The backend returned no raycast collection.");
            var hits = new List<SpatialRaycastHit<P>>(source.Count);

            foreach (var hit in source)
            {
                var collider = Resolve(hit.Collider, filter ?? SpatialQueryFilter.Default);
                if (collider != null)
                    hits.Add(new SpatialRaycastHit<P>(collider, hit.Point, hit.Normal, hit.Distance));
            }

            hits.Sort((left, right) => left.Distance.CompareTo(right.Distance));
            return hits.AsReadOnly();
        }

        private ColliderHandle<P> Resolve(IColliderObject<P> colliderObject, SpatialQueryFilter filter)
        {
            if (colliderObject == null || !ReferenceEquals(colliderObject.Agency, Agency))
                throw new InvalidOperationException("The agency returned a foreign or missing collider object.");
            if (!_colliderMap.TryGetValue(colliderObject, out var handle) || handle.IsBoundary || !handle.IsValid)
                return null;
            return (handle.AppliedLayers & filter.LayerMask) != 0 && (filter.IncludeTriggers || !handle.IsTrigger)
                ? handle : null;
        }

        protected IReadOnlyList<ColliderHandle<P>> CopyColliders(
            IReadOnlyList<IColliderObject<P>> source, SpatialQueryFilter filter)
        {
            if (source == null) throw new InvalidOperationException("The agency returned no overlap collection.");
            var seen = new HashSet<ColliderHandle<P>>();
            var result = new List<ColliderHandle<P>>();
            foreach (var colliderObject in source)
            {
                var handle = Resolve(colliderObject, filter);
                if (handle != null && seen.Add(handle)) result.Add(handle);
            }
            return result.AsReadOnly();
        }

        protected T BindCreated<T>(IColliderObject<P> colliderObject, object subject,
            ColliderCallbacks<P> callbacks, uint layers, uint masks) where T : ColliderHandle<P>
        {
            if (colliderObject == null || !ReferenceEquals(colliderObject.Agency, Agency))
                throw new InvalidOperationException("The agency created a missing or foreign collider object.");
            try
            {
                var handle = BindCollider(colliderObject, subject, callbacks, layers, masks);
                if (handle is T result) return result;
                handle.Dispose();
                throw new InvalidOperationException("The agency created the wrong collider shape.");
            }
            catch
            {
                if (ReferenceEquals(colliderObject.Agency, Agency) && colliderObject.Handle == null)
                    colliderObject.Dispose();
                throw;
            }
        }

        private void Receive(AgencyCollisionNotification<P> notification)
        {
            if (IsDisposed) return;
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
            _notifications.Enqueue(new CollisionNotification<P>(new CollisionPair<P>(first, second),
                notification.IsTrigger, notification.Phase, notification.RelationshipId, notification.ContactPoints));
        }

        private static List<CollisionNotification<P>> ReconcileRelations(SpatialHandle[] handles)
        {
            var exits = new List<CollisionNotification<P>>();
            foreach (ColliderHandle<P> handle in handles)
            {
                foreach (var relation in handle.Relations.Values)
                {
                    var start = relation.Start;
                    if (!ReferenceEquals(start.Pair.First, handle)) continue;
                    relation.Ended |= !start.Holds;
                    if (relation.Ended) exits.Add(new CollisionNotification<P>(
                        start.Pair, start.IsTrigger, CollisionPhase.Exit, start.RelationshipId));
                }
            }
            return exits;
        }

        private void Dispatch(CollisionNotification<P> notification)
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
                current = new CollisionRelation<P>(notification);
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
                        var reversed = new List<ContactPoint<P>>();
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

        private void Unsubscribe(CollisionNotification<P> notification, Action<CollisionPair<P>> handler)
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
            var handle = (ColliderHandle<P>)value;
            _colliderMap.Remove(handle.ColliderObject);
            foreach (var entry in handle.Relations)
            {
                var other = entry.Key.Other;
                other.Relations.Remove((handle, entry.Key.Trigger));
                other.RebuildCollisions();
            }
            handle.Relations.Clear();
            if (!IsDisposed && handle.IsBoundary && _walls != null && _walls.Contains(handle))
                ReplaceBounds(Bounds, null);
        }

        protected override void OnDispose()
        {
            _walls = null;
            Bounds = null;
            Agency.Disposed -= Dispose;
            _colliderMap.Clear();
            var unsubscribe = _unsubscribe;
            _unsubscribe = null;
            _notifications.Clear();
            _collisionEnter = null;
            _collisionExit = null;
            _triggerEnter = null;
            _triggerExit = null;
            unsubscribe?.Invoke();
        }
    }
}
