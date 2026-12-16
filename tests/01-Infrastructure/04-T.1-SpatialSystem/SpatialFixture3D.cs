using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Tests
{
    internal class SpatialFixture3D : IDisposable
    {
        internal class Cell<T>
        {
            public T Value;
            public SpatialProperty<T> Property => new(() => Value, value => Value = value);
            public Cell(T value) => Value = value;
        }

        internal class ColliderState
        {
            public bool Alive = true;
            public int Releases;
            public bool Active = true;
            public Func<bool> Check;
            public Action Prepare;
            public Cell<Transform3D> Pose = new(new(Vector3.Zero, Quaternion.Identity));
            public Cell<bool> Enabled = new(true);
            public Cell<bool> Trigger = new(false);
            public Cell<uint> Layers = new(1U);
            public Cell<uint> Masks = new(uint.MaxValue);
        }

        public bool Alive = true;
        public int Releases;
        public int Disconnects;
        public CollisionAgency3D Agency;
        public CollisionSpace3D Space;
        public ColliderHandle3D First;
        public ColliderHandle3D Second;
        public ColliderObject3D FirstObject;
        public ColliderObject3D SecondObject;
        public ColliderState FirstState = new();
        public ColliderState SecondState = new();
        public List<SpatialRaycastHit<Vector3>> Hits = new();
        public List<ColliderHandle3D> Overlaps = new();
        public Action<CollisionNotification<Vector3>> Notify;
        public Vector3 LastDirection;
        public Vector3 LastPoint;
        public SpatialQueryFilter LastFilter;
        public int QueryCount;
        public int UpdateCount;
        public float ElapsedTime;
        public Action<float> OnUpdate;
        public Action OnQuery;
        private long _nextRelationship;
        private readonly Dictionary<ColliderHandle<Vector3>, IColliderObject<Vector3>> _objects = new();
        private readonly Dictionary<bool, long> _nativeRelationships = new();
        private readonly Dictionary<bool, long> _lastRelationships = new();


        public SpatialFixture3D()
        {
            Agency = new CollisionAgency3D(new CollisionAgencyBindings3D(
                () => Alive,
                (origin, direction, distance, filter) =>
                {
                    QueryCount++;
                    OnQuery?.Invoke();
                    LastDirection = direction;
                    LastFilter = filter;
                    return Hits.ConvertAll(hit => new AgencyRaycastHit<Vector3>(
                        hit.Collider.ColliderObject, hit.Point, hit.Normal, hit.Distance));
                },
                (point, filter) => { LastPoint = point; return Capture(filter); },
                (pose, size, filter) => Capture(filter),
                (center, radius, filter) => Capture(filter),
                (first, second, radius, filter) => Capture(filter),
                notify =>
                {
                    Notify = value =>
                    {
                        var first = ObjectOf(value.Pair.First);
                        var second = ObjectOf(value.Pair.Second);
                        notify(first == null || second == null ? default : new AgencyCollisionNotification<Vector3>(
                            first, second, value.IsTrigger, value.Phase, value.RelationshipId, value.ContactPoints));
                    };
                    return () => Disconnects++;
                },
                new CollisionAgencyWorldBindings3D(
                    deltaTime => { UpdateCount++; ElapsedTime += deltaTime; OnUpdate?.Invoke(deltaTime); },
                    CreateBox, CreateSphere, CreateCapsule),
                () => Releases++));
            Space = new CollisionSpace3D();
            Space.Connect(Agency);
            First = Create(Bindings(FirstState));
            Second = Create(Bindings(SecondState));
            FirstObject = (ColliderObject3D)First.ColliderObject;
            SecondObject = (ColliderObject3D)Second.ColliderObject;
        }

        public ColliderBindings3D Bindings(ColliderState state) => new(
            state.Pose.Property, state.Enabled.Property, state.Trigger.Property,
            () => state.Check?.Invoke() ?? state.Alive,
            (layers, masks) => { state.Layers.Value = layers; state.Masks.Value = masks; }, () => state.Releases++,
                () => state.Active,
            () =>
            {
                state.Prepare?.Invoke();
                if (!state.Enabled.Value || !state.Active) _nativeRelationships.Clear();
                else _nativeRelationships.Remove(!(FirstState.Trigger.Value || SecondState.Trigger.Value));
            });

        private static ColliderState CreatedState(Transform3D pose)
        {
            var state = new ColliderState();
            state.Pose.Value = pose;
            return state;
        }

        private static void Filter(ColliderState state, uint layers, uint masks)
        {
            state.Layers.Value = layers;
            state.Masks.Value = masks;
        }

        private IColliderObject3D CreateBox(Transform3D pose, Vector3 size)
        {
            var state = CreatedState(pose);
            return new ColliderObject3D(Agency, new BoxColliderBindings3D(new Cell<Vector3>(size).Property,
                new Cell<Vector3>(Vector3.Zero).Property, state.Pose.Property, state.Enabled.Property,
                state.Trigger.Property, () => state.Alive, (layers, masks) => Filter(state, layers, masks),
                () => state.Releases++));
        }

        private IColliderObject3D CreateSphere(Transform3D pose, float radius)
        {
            var state = CreatedState(pose);
            return new ColliderObject3D(Agency, new SphereColliderBindings3D(new Cell<float>(radius).Property,
                new Cell<Vector3>(Vector3.Zero).Property, state.Pose.Property, state.Enabled.Property,
                state.Trigger.Property, () => state.Alive, (layers, masks) => Filter(state, layers, masks),
                () => state.Releases++));
        }

        private IColliderObject3D CreateCapsule(Transform3D pose, float radius, float height,
            CapsuleDirection3D direction)
        {
            var state = CreatedState(pose);
            return new ColliderObject3D(Agency, new CapsuleColliderBindings3D(new Cell<float>(radius).Property,
                new Cell<float>(height).Property, new Cell<Vector3>(Vector3.Zero).Property,
                new Cell<CapsuleDirection3D>(direction).Property, state.Pose.Property, state.Enabled.Property,
                state.Trigger.Property, () => state.Alive, (layers, masks) => Filter(state, layers, masks),
                () => state.Releases++));
        }

        public ColliderHandle3D Create(ColliderBindings3D bindings)
        {
            var colliderObject = new ColliderObject3D(Agency, bindings);
            var handle = SpatialTestEvents3D.Bind(Space, colliderObject, new object());
            _objects[handle] = colliderObject;
            return handle;
        }

        // Engine notifications may still name an object after its handle let go of it.
        private IColliderObject<Vector3> ObjectOf(ColliderHandle<Vector3> handle)
        {
            if (handle == null) return null;
            var colliderObject = handle.ColliderObject;
            if (colliderObject != null) _objects[handle] = colliderObject;
            else _objects.TryGetValue(handle, out colliderObject);
            return colliderObject;
        }

        private IReadOnlyList<IColliderObject<Vector3>> Capture(SpatialQueryFilter filter)
        {
            QueryCount++;
            OnQuery?.Invoke();
            LastFilter = filter;
            return Overlaps.ConvertAll(handle => handle.ColliderObject);
        }

        public void Send(bool entering, bool trigger = false, bool reverse = false)
        {
            if (entering && !_nativeRelationships.ContainsKey(trigger))
            {
                _nativeRelationships[trigger] = ++_nextRelationship;
                _lastRelationships[trigger] = _nextRelationship;
            }
            if (!_lastRelationships.TryGetValue(trigger, out var id)) id = ++_nextRelationship;
            if (!entering) _nativeRelationships.Remove(trigger);
            Notify(new CollisionNotification<Vector3>(
                reverse ? new CollisionPair<Vector3>(
                    Second,
                    First) : new CollisionPair<Vector3>(First, Second), trigger,
                        entering ? CollisionPhase.Enter : CollisionPhase.Exit, id));
        }

        public void Dispose()
        {
            try { Space.Dispose(); }
            finally { Agency.Dispose(); }
        }
    }
}
