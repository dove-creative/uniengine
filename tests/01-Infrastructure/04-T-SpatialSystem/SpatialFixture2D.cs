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
        public ColliderState FirstState = new();
        public ColliderState SecondState = new();
        public List<SpatialRaycastHit<Vector2>> Hits = new();
        public List<ColliderHandle2D> Overlaps = new();
        public Action<CollisionNotification<Vector2>> Notify;
        public Vector2 LastDirection;
        public SpatialQueryFilter LastFilter;
        public int QueryCount;
        public int UpdateCount;
        public float ElapsedTime;
        public Action<float> OnUpdate;
        public Action BeforeCreateBox;
        private long _nextRelationship;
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
                (pose, size, filter) => Capture(filter),
                (center, radius, filter) => Capture(filter),
                (pose, size, direction, filter) => Capture(filter),
                notify =>
                {
                    Notify = value => notify(value.Pair.First == null || value.Pair.Second == null ? default :
                        new AgencyCollisionNotification<Vector2>(value.Pair.First.ColliderObject,
                            value.Pair.Second.ColliderObject,
                            value.IsTrigger, value.Phase, value.RelationshipId, value.ContactPoints));
                    return () => Disconnects++;
                },
                new CollisionAgencyWorldBindings2D(
                    deltaTime => { UpdateCount++; ElapsedTime += deltaTime; OnUpdate?.Invoke(deltaTime); },
                    CreateBox, CreateCircle, CreateCapsule),
                () => Releases++));
            Space = new CollisionSpace2D(Agency);
            First = Create(Bindings(FirstState));
            Second = Create(Bindings(SecondState));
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

        private ColliderBindings2D CreatedBindings(Transform2D pose)
        {
            var state = new ColliderState();
            state.Pose.Value = pose;
            return new ColliderBindings2D(
                state.Pose.Property, state.Enabled.Property, state.Trigger.Property,
                () => state.Alive, (layers, masks) => { state.Layers.Value = layers; state.Masks.Value = masks; },
                () => state.Releases++);
        }

        private IColliderObject2D CreateBox(Transform2D pose, Vector2 size)
        {
            BeforeCreateBox?.Invoke();
            return new ShapeColliderObject(Agency, CreatedBindings(pose),
                (space, colliderObject, subject, callbacks, layers, masks) =>
                new BoxCollider2D(space, colliderObject, new Cell<Vector2>(size).Property,
                    new Cell<Vector2>(Vector2.Zero).Property, subject, callbacks, layers, masks));
        }

        private IColliderObject2D CreateCircle(Transform2D pose, float radius) => new ShapeColliderObject(
            Agency, CreatedBindings(pose), (space, colliderObject, subject, callbacks, layers, masks) =>
                new CircleCollider2D(space, colliderObject, new Cell<float>(radius).Property,
                    new Cell<Vector2>(Vector2.Zero).Property, subject, callbacks, layers, masks));
        private IColliderObject2D CreateCapsule(Transform2D pose, Vector2 size, CapsuleDirection2D direction)
            => new ShapeColliderObject(
            Agency, CreatedBindings(pose), (space, colliderObject, subject, callbacks, layers, masks) =>
                new CapsuleCollider2D(space, colliderObject, new Cell<Vector2>(size).Property,
                    new Cell<Vector2>(Vector2.Zero).Property, new Cell<CapsuleDirection2D>(direction).Property,
                    subject, callbacks, layers, masks));

        public ColliderHandle2D Create(ColliderBindings2D bindings) =>
            SpatialTestEvents2D.Bind(Space, new ColliderObject2D(Agency, bindings), new object());

        private sealed class ShapeColliderObject : ColliderObject2D
        {
            private readonly Func<CollisionSpace<Vector2>, IColliderObject2D, object, ColliderCallbacks<Vector2>,
                uint, uint,
                ColliderHandle2D> _create;
            public ShapeColliderObject(CollisionAgency2D agency, ColliderBindings2D bindings,
                Func<CollisionSpace<Vector2>, IColliderObject2D, object, ColliderCallbacks<Vector2>, uint, uint,
                    ColliderHandle2D> create) : base(agency, bindings) => _create = create;
            public override ColliderHandle2D CreateHandle(CollisionSpace<Vector2> space, object subject,
                ColliderCallbacks<Vector2> callbacks, uint layers, uint masks) =>
                _create(space, this, subject, callbacks, layers, masks);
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

        public void Dispose() => Space.Dispose();
    }
}
