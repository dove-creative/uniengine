using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionSpace3D : SpatialSpace
    {
        public ICollisionAgency3D Agency { get; }
        // Control
        public event Action<CollisionPair3D> CollisionEnter
        {
            add { ThrowIfInvalid(); _collisionEnter += value; }
            remove => _collisionEnter -= value;
        }
        public event Action<CollisionPair3D> CollisionExit
        {
            add { ThrowIfInvalid(); _collisionExit += value; }
            remove => _collisionExit -= value;
        }
        public event Action<CollisionPair3D> TriggerEnter
        {
            add { ThrowIfInvalid(); _triggerEnter += value; }
            remove => _triggerEnter -= value;
        }
        public event Action<CollisionPair3D> TriggerExit
        {
            add { ThrowIfInvalid(); _triggerExit += value; }
            remove => _triggerExit -= value;
        }


        private readonly CollisionAgencyBindings3D _bindings;
        private Action _unsubscribe;
        private bool _updating;
        private readonly Dictionary<IColliderComponent3D, ColliderHandle3D> _colliderMap = new();
        private readonly Queue<CollisionNotification3D> _notifications = new();
        private Action<CollisionPair3D> _collisionEnter;
        private Action<CollisionPair3D> _collisionExit;
        private Action<CollisionPair3D> _triggerEnter;
        private Action<CollisionPair3D> _triggerExit;


        public CollisionSpace3D(ICollisionAgency3D agency)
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
            }
            catch { agency.CancelConnection(); throw; }
        }

        public ColliderHandle3D BindCollider(IColliderComponent3D component, object subject,
            ColliderCallbacks3D callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(component, nameof(component));
            SpatialValidation.Required(subject, nameof(subject));
            if (!ReferenceEquals(Agency, component.Agency))
                throw new ArgumentException("The component belongs to another agency.", nameof(component));
            if (!component.IsValid) throw new ObjectDisposedException(nameof(component));
            if (component.Handle != null) throw new InvalidOperationException("The component is already connected.");
            var handle = component.CreateHandle(this, subject, callbacks, layers, masks);
            if (handle != null && ReferenceEquals(handle.Space, this) && ReferenceEquals(handle.Component, component)
                && ReferenceEquals(component.Handle, handle) && handle.IsValid) return handle;
            if (handle != null && ReferenceEquals(handle.Space, this)
                && ReferenceEquals(handle.Component, component)) handle.Dispose();
            throw new InvalidOperationException("The component created an invalid domain handle.");
        }

        internal void RegisterCollider(ColliderHandle3D collider, IColliderComponent3D component)
        {
            _colliderMap.Add(component, collider);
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
                foreach (ColliderHandle3D handle in handles) handle.FreezeSettings();
                foreach (ColliderHandle3D handle in handles) handle.ApplySettings();
                foreach (ColliderHandle3D handle in handles) handle.Prepare();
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
                foreach (ColliderHandle3D handle in SnapshotHandles())
                {
                    if (!IsValid) return;
                    handle.RebuildOthers();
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

        public BoxCollider3D CreateBoxCollider(object subject, Vector3 size, Transform3D? pose = null,
            ColliderCallbacks3D callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            return BindCreated<BoxCollider3D>(_bindings.World.CreateBox(actualPose, size), subject, callbacks,
                layers, masks);
        }

        public SphereCollider3D CreateSphereCollider(object subject, float radius, Transform3D? pose = null,
            ColliderCallbacks3D callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Nonnegative(radius, nameof(radius));
            return BindCreated<SphereCollider3D>(_bindings.World.CreateSphere(actualPose, radius), subject,
                callbacks, layers, masks);
        }

        protected Transform3D CreationPose(Transform3D? pose)
        {
            ThrowIfInvalid();
            var actualPose = pose ?? new Transform3D(Vector3.Zero, Quaternion.Identity);
            SpatialValidation.Pose(actualPose, nameof(pose));
            return actualPose;
        }

        public CapsuleCollider3D CreateCapsuleCollider(object subject, float radius, float height,
            CapsuleDirection3D direction = CapsuleDirection3D.Y, Transform3D? pose = null,
            ColliderCallbacks3D callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Nonnegative(radius, nameof(radius));
            SpatialValidation.Nonnegative(height, nameof(height));
            SpatialValidation.EnumValue(direction, nameof(direction));
            return BindCreated<CapsuleCollider3D>(_bindings.World.CreateCapsule(actualPose, radius, height,
                direction), subject, callbacks, layers, masks);
        }


        public bool Raycast(
            Vector3 origin, Vector3 direction, out SpatialRaycastHit3D hit,
            float maxDistance = float.PositiveInfinity, SpatialQueryFilter? filter = null)
        {
            var hits = RaycastAll(origin, direction, maxDistance, filter);
            hit = hits.Count == 0 ? default : hits[0];
            return hits.Count != 0;
        }

        public IReadOnlyList<SpatialRaycastHit3D> RaycastAll(
            Vector3 origin, Vector3 direction,
            float maxDistance = float.PositiveInfinity, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(origin, nameof(origin));
            SpatialValidation.Vector(direction, nameof(direction));
            SpatialValidation.Distance(maxDistance, nameof(maxDistance));
            var normalized = SpatialValidation.Direction(direction, nameof(direction));

            var source = _bindings.RaycastAll(origin, normalized, maxDistance, filter ?? SpatialQueryFilter.Default)
                ?? throw new InvalidOperationException("The backend returned no raycast collection.");
            var hits = new List<SpatialRaycastHit3D>(source.Count);

            foreach (var hit in source)
            {
                var collider = Resolve(hit.Collider, filter ?? SpatialQueryFilter.Default);
                if (collider != null)
                    hits.Add(new SpatialRaycastHit3D(collider, hit.Point, hit.Normal, hit.Distance));
            }

            hits.Sort((left, right) => left.Distance.CompareTo(right.Distance));
            return hits.AsReadOnly();
        }

        public IReadOnlyList<ColliderHandle3D> OverlapBox(Transform3D pose, Vector3 size,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Pose(pose, nameof(pose));
            SpatialValidation.Size(size, nameof(size));
            return CopyColliders(_bindings.OverlapBox(pose, size, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle3D> OverlapSphere(Vector3 center, float radius,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(center, nameof(center));
            SpatialValidation.Nonnegative(radius, nameof(radius));
            return CopyColliders(_bindings.OverlapSphere(center, radius, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle3D> OverlapCapsule(
            Vector3 firstCenter, Vector3 secondCenter, float radius, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(firstCenter, nameof(firstCenter));
            SpatialValidation.Vector(secondCenter, nameof(secondCenter));
            SpatialValidation.Nonnegative(radius, nameof(radius));
            return CopyColliders(_bindings.OverlapCapsule(
                firstCenter,
                secondCenter,
                radius,
                filter ?? SpatialQueryFilter.Default), filter ?? SpatialQueryFilter.Default);
        }


        private ColliderHandle3D Resolve(IColliderComponent3D component, SpatialQueryFilter filter)
        {
            if (component == null || !ReferenceEquals(component.Agency, Agency))
                throw new InvalidOperationException("The agency returned a foreign or missing component.");
            if (!_colliderMap.TryGetValue(component, out var handle) || !handle.IsValid) return null;
            return (handle.AppliedLayers & filter.LayerMask) != 0 && (filter.IncludeTriggers || !handle.IsTrigger)
                ? handle : null;
        }

        private IReadOnlyList<ColliderHandle3D> CopyColliders(
            IReadOnlyList<IColliderComponent3D> source, SpatialQueryFilter filter)
        {
            if (source == null) throw new InvalidOperationException("The agency returned no overlap collection.");
            var seen = new HashSet<ColliderHandle3D>();
            var result = new List<ColliderHandle3D>();
            foreach (var component in source)
            {
                var handle = Resolve(component, filter);
                if (handle != null && seen.Add(handle)) result.Add(handle);
            }
            return result.AsReadOnly();
        }

        private T BindCreated<T>(IColliderComponent3D component, object subject,
            ColliderCallbacks3D callbacks, uint layers, uint masks) where T : ColliderHandle3D
        {
            if (component == null || !ReferenceEquals(component.Agency, Agency))
                throw new InvalidOperationException("The agency returned a missing or foreign created component.");
            try
            {
                var handle = BindCollider(component, subject, callbacks, layers, masks);
                if (handle is T result) return result;
                handle.Dispose();
                throw new InvalidOperationException("The agency created the wrong collider shape.");
            }
            catch
            {
                if (ReferenceEquals(component.Agency, Agency) && component.Handle == null) component.Dispose();
                throw;
            }
        }

        private void Receive(AgencyCollisionNotification3D notification)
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
            _notifications.Enqueue(new CollisionNotification3D(new CollisionPair3D(first, second),
                notification.IsTrigger, notification.Phase, notification.RelationshipId, notification.ContactPoints));
        }

        private static List<CollisionNotification3D> ReconcileRelations(SpatialHandle[] handles)
        {
            var exits = new List<CollisionNotification3D>();
            foreach (ColliderHandle3D handle in handles)
            {
                foreach (var relation in handle.Relations.Values)
                {
                    var start = relation.Start;
                    if (!ReferenceEquals(start.Pair.First, handle)) continue;
                    relation.Ended |= !start.Holds;
                    if (relation.Ended) exits.Add(new CollisionNotification3D(
                        start.Pair, start.IsTrigger, CollisionPhase.Exit, start.RelationshipId));
                }
            }
            return exits;
        }

        private void Dispatch(CollisionNotification3D notification)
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
                current = new CollisionRelation3D(notification);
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
                        var reversed = new List<ContactPoint3D>();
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
            first.RebuildOthers();
            second.RebuildOthers();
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

        private void Unsubscribe(CollisionNotification3D notification, Action<CollisionPair3D> handler)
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
            var handle = (ColliderHandle3D)value;
            _colliderMap.Remove(handle.Component);
            foreach (var entry in handle.Relations)
            {
                var other = entry.Key.Other;
                other.Relations.Remove((handle, entry.Key.Trigger));
                other.RebuildOthers();
            }
            handle.Relations.Clear();
        }

        protected override void OnDispose()
        {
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
