using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Tests
{
    internal class SpatialFixture2D : IDisposable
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
            public Cell<Transform2D> Pose = new(new(Vector2.Zero, 0f));
            public Cell<bool> Enabled = new(true);
            public Cell<bool> Trigger = new(false);
            public Cell<uint> Layers = new(1U);
            public Cell<uint> Masks = new(uint.MaxValue);
        }

        public bool Alive = true;
        public int Releases;
        public int Disconnects;
        public CollisionAgency2D Agency;
        public CollisionSpace2D Space;
        public ColliderHandle2D First;
        public ColliderHandle2D Second;
        public ColliderObject2D FirstObject;
        public ColliderObject2D SecondObject;
        public ColliderState FirstState = new();
        public ColliderState SecondState = new();
        public List<SpatialRaycastHit<Vector2>> Hits = new();
        public List<ColliderHandle2D> Overlaps = new();
        public Action<CollisionNotification<Vector2>> Notify;
        public Vector2 LastDirection;
        public Vector2 LastPoint;
        public SpatialQueryFilter LastFilter;
        public int QueryCount;
        public int UpdateCount;
        public float ElapsedTime;
        public Action<float> OnUpdate;
        public Action BeforeCreateBox;
        private long _nextRelationship;
        private readonly Dictionary<ColliderHandle<Vector2>, IColliderObject<Vector2>> _objects = new();
        private readonly Dictionary<bool, long> _nativeRelationships = new();
        private readonly Dictionary<bool, long> _lastRelationships = new();


        public SpatialFixture2D()
        {
            Agency = new CollisionAgency2D(new CollisionAgencyBindings2D(
                () => Alive,
                (origin, direction, distance, filter) =>
                {
                    QueryCount++;
                    LastDirection = direction;
                    LastFilter = filter;
                    return Hits.ConvertAll(hit => new AgencyRaycastHit<Vector2>(
                        hit.Collider.ColliderObject, hit.Point, hit.Normal, hit.Distance));
                },
                (point, filter) => { LastPoint = point; return Capture(filter); },
                (pose, size, filter) => Capture(filter),
                (center, radius, filter) => Capture(filter),
                (pose, size, direction, filter) => Capture(filter),
                notify =>
                {
                    Notify = value =>
                    {
                        var first = ObjectOf(value.Pair.First);
                        var second = ObjectOf(value.Pair.Second);
                        notify(first == null || second == null ? default : new AgencyCollisionNotification<Vector2>(
                            first, second, value.IsTrigger, value.Phase, value.RelationshipId, value.ContactPoints));
                    };
                    return () => Disconnects++;
                },
                new CollisionAgencyWorldBindings2D(
                    deltaTime => { UpdateCount++; ElapsedTime += deltaTime; OnUpdate?.Invoke(deltaTime); },
                    CreateBox, CreateCircle, CreateCapsule),
                () => Releases++));
            Space = new CollisionSpace2D();
            Space.Connect(Agency);
            First = Create(Bindings(FirstState));
            Second = Create(Bindings(SecondState));
            FirstObject = (ColliderObject2D)First.ColliderObject;
            SecondObject = (ColliderObject2D)Second.ColliderObject;
        }

        public ColliderBindings2D Bindings(ColliderState state) => new(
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

        private static ColliderState CreatedState(Transform2D pose)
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

        private IColliderObject2D CreateBox(Transform2D pose, Vector2 size)
        {
            BeforeCreateBox?.Invoke();
            var state = CreatedState(pose);
            return new ColliderObject2D(Agency, new BoxColliderBindings2D(new Cell<Vector2>(size).Property,
                new Cell<Vector2>(Vector2.Zero).Property, state.Pose.Property, state.Enabled.Property,
                state.Trigger.Property, () => state.Alive, (layers, masks) => Filter(state, layers, masks),
                () => state.Releases++));
        }

        private IColliderObject2D CreateCircle(Transform2D pose, float radius)
        {
            var state = CreatedState(pose);
            return new ColliderObject2D(Agency, new CircleColliderBindings2D(new Cell<float>(radius).Property,
                new Cell<Vector2>(Vector2.Zero).Property, state.Pose.Property, state.Enabled.Property,
                state.Trigger.Property, () => state.Alive, (layers, masks) => Filter(state, layers, masks),
                () => state.Releases++));
        }

        private IColliderObject2D CreateCapsule(Transform2D pose, Vector2 size, CapsuleDirection2D direction)
        {
            var state = CreatedState(pose);
            return new ColliderObject2D(Agency, new CapsuleColliderBindings2D(new Cell<Vector2>(size).Property,
                new Cell<Vector2>(Vector2.Zero).Property, new Cell<CapsuleDirection2D>(direction).Property,
                state.Pose.Property, state.Enabled.Property, state.Trigger.Property, () => state.Alive,
                (layers, masks) => Filter(state, layers, masks), () => state.Releases++));
        }

        public ColliderHandle2D Create(ColliderBindings2D bindings)
        {
            var colliderObject = new ColliderObject2D(Agency, bindings);
            var handle = SpatialTestEvents2D.Bind(Space, colliderObject, new object());
            _objects[handle] = colliderObject;
            return handle;
        }

        // Engine notifications may still name an object after its handle let go of it.
        private IColliderObject<Vector2> ObjectOf(ColliderHandle<Vector2> handle)
        {
            if (handle == null) return null;
            var colliderObject = handle.ColliderObject;
            if (colliderObject != null) _objects[handle] = colliderObject;
            else _objects.TryGetValue(handle, out colliderObject);
            return colliderObject;
        }

        private IReadOnlyList<IColliderObject<Vector2>> Capture(SpatialQueryFilter filter)
        {
            QueryCount++;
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
            Notify(new CollisionNotification<Vector2>(
                reverse ? new CollisionPair<Vector2>(
                    Second,
                    First) : new CollisionPair<Vector2>(First, Second), trigger,
                        entering ? CollisionPhase.Enter : CollisionPhase.Exit, id));
        }

        public void Dispose()
        {
            try { Space.Dispose(); }
            finally { Agency.Dispose(); }
        }
    }
}
